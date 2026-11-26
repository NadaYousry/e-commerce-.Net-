import { createContext, useCallback, useContext, useEffect, useState } from 'react'
import { apiRequest, onUnauthorized } from './api'
import { useRouter } from './router'

const StoreContext = createContext(null)

const EMPTY_CART = {
  lines: [],
  itemCount: 0,
  subtotal: 0,
  discountTotal: 0,
  deliveryFee: 0,
  total: 0,
  hasIssues: false,
  notices: [],
}

function readJson(key, fallback) {
  try {
    const raw = localStorage.getItem(key)
    return raw ? JSON.parse(raw) : fallback
  } catch {
    return fallback
  }
}

// Reads the "exp" claim (seconds since 1970) from the JWT payload. Decoding is fine here:
// it's only used to log out on time. The server still verifies the signature on every request.
function tokenExpiry(token) {
  try {
    const payload = JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')))
    return payload.exp * 1000
  } catch {
    return 0
  }
}

function readSession() {
  const token = localStorage.getItem('token') ?? ''
  const user = readJson('user', null)
  if (!token || !user || tokenExpiry(token) <= Date.now()) {
    return { token: '', user: null }
  }
  return { token, user }
}

function persist(key, value) {
  if (value === null || value === '') {
    localStorage.removeItem(key)
  } else {
    localStorage.setItem(key, typeof value === 'string' ? value : JSON.stringify(value))
  }
}

// Earlier versions kept the cart in localStorage. Its items are sent to the server cart once, then forgotten.
// Kept in a module variable so React's StrictMode (which runs effects twice in development) imports only once.
let legacyCartImport = null
function importLegacyCartOnce(token) {
  legacyCartImport ??= (async () => {
    const legacy = readJson('cart', [])
    localStorage.removeItem('cart')
    for (const item of Array.isArray(legacy) ? legacy : []) {
      await apiRequest('/api/cart/items', { method: 'POST', token, body: { productId: item.productId, quantity: item.quantity } })
        .catch(() => {}) // a product that's gone or sold out is simply skipped
    }
  })()
  return legacyCartImport
}

export function StoreProvider({ children }) {
  const { navigate } = useRouter()
  const [session, setSession] = useState(readSession)
  const { token, user } = session
  // The cart lives in the database. This is the last copy the API sent: null until the first load.
  const [cart, setCart] = useState(null)
  const [cartError, setCartError] = useState('')

  // UI hints only; the API enforces roles on every endpoint.
  const isAdmin = Boolean(user?.roles?.includes('Admin'))
  const isEditor = Boolean(user?.roles?.includes('Editor'))
  // Staff (admins and editors) work in the dashboard and never shop.
  const isStaff = isAdmin || isEditor
  const isCustomer = Boolean(user?.roles?.includes('Customer'))

  useEffect(() => {
    persist('token', token)
    persist('user', user)
  }, [token, user])

  const fetchCart = useCallback(() => apiRequest('/api/cart', { token }), [token])

  // Load the cart whenever the identity changes: on start, after sign-in (the server has merged the
  // guest cart into the account) and after sign-out (the cart now belongs to this browser's guest cookie).
  useEffect(() => {
    if (isStaff) {
      return undefined // staff don't shop, so they have no cart (see shownCart below)
    }

    let ignore = false
    importLegacyCartOnce(token)
      .then(fetchCart)
      .then((data) => {
        if (!ignore) {
          setCart(data)
          setCartError('')
        }
      })
      .catch((error) => !ignore && setCartError(error.message))
    return () => {
      ignore = true
    }
  }, [token, isStaff, fetchCart])

  const refreshCart = useCallback(async () => {
    try {
      setCart(await fetchCart())
      setCartError('')
    } catch (error) {
      setCartError(error.message)
    }
  }, [fetchCart])

  // Every cart change goes to the API, which answers with the whole updated, re-priced cart.
  const changeCart = useCallback(async (path, options) => {
    const data = await apiRequest(path, { ...options, token })
    setCart(data)
    return data
  }, [token])

  const addToCart = useCallback((product, quantity = 1) =>
    changeCart('/api/cart/items', { method: 'POST', body: { productId: product.id, quantity } }), [changeCart])

  const setQuantity = useCallback((productId, quantity) =>
    changeCart(`/api/cart/items/${productId}`, { method: 'PUT', body: { quantity } }), [changeCart])

  const removeFromCart = useCallback((productId) =>
    changeCart(`/api/cart/items/${productId}`, { method: 'DELETE' }), [changeCart])

  // Signing out: the server moves the account's cart to this browser's guest cookie, so it stays visible.
  // The token is dropped even if that call fails (e.g. offline).
  const logout = useCallback(async () => {
    if (token) {
      await apiRequest('/api/auth/logout', { method: 'POST', token }).catch(() => {})
    }
    setSession({ token: '', user: null })
  }, [token])

  // The token was rejected (expired, deactivated, role changed). It can't be used to sign out on the server,
  // so the cart stays with the account and comes back at the next sign-in.
  const endSession = useCallback(() => {
    setSession({ token: '', user: null })
    const here = window.location.pathname + window.location.search
    navigate(`/login?expired=1&redirect=${encodeURIComponent(here)}`, { replace: true })
  }, [navigate])

  // Any 401 on an authenticated request ends the session.
  useEffect(() => onUnauthorized(endSession), [endSession])

  // Also sign out when the token's lifetime runs out while the app is open.
  useEffect(() => {
    if (!token) {
      return undefined
    }
    const timer = setTimeout(endSession, Math.max(0, tokenExpiry(token) - Date.now()))
    return () => clearTimeout(timer)
  }, [token, endSession])

  function signIn(data) {
    setSession({
      token: data.token,
      user: {
        email: data.email,
        displayName: data.displayName,
        roles: data.roles ?? [],
        // Signed in with an admin-issued temporary password: App shows only the change-password screen.
        mustChangePassword: Boolean(data.mustChangePassword),
      },
    })
  }

  const shownCart = isStaff ? EMPTY_CART : cart

  const value = {
    token,
    user,
    isAdmin,
    isEditor,
    isStaff,
    isCustomer,
    cart: shownCart,
    cartLines: shownCart?.lines ?? [],
    cartError,
    itemCount: shownCart?.itemCount ?? 0,
    refreshCart,
    addToCart,
    setQuantity,
    removeFromCart,
    signIn,
    logout,
  }

  return <StoreContext value={value}>{children}</StoreContext>
}

export function useStore() {
  return useContext(StoreContext)
}
