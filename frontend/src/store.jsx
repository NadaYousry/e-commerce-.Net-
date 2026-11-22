import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import { onUnauthorized } from './api'
import { useRouter } from './router'

const StoreContext = createContext(null)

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

export function StoreProvider({ children }) {
  const { navigate } = useRouter()
  const [cart, setCart] = useState(() => readJson('cart', []))
  const [session, setSession] = useState(readSession)
  const { token, user } = session

  useEffect(() => {
    persist('cart', cart.length ? cart : null)
  }, [cart])

  useEffect(() => {
    persist('token', token)
    persist('user', user)
  }, [token, user])

  // Clears everything tied to the signed-in user: token, profile and cart.
  const logout = useCallback(() => {
    setSession({ token: '', user: null })
    setCart([])
  }, [])

  const endSession = useCallback(() => {
    logout()
    const here = window.location.pathname + window.location.search
    navigate(`/login?expired=1&redirect=${encodeURIComponent(here)}`, { replace: true })
  }, [logout, navigate])

  // Any 401 on an authenticated request (expired, deactivated, role changed) ends the session.
  useEffect(() => onUnauthorized(endSession), [endSession])

  // Also sign out when the token's lifetime runs out while the app is open.
  useEffect(() => {
    if (!token) {
      return undefined
    }
    const timer = setTimeout(endSession, Math.max(0, tokenExpiry(token) - Date.now()))
    return () => clearTimeout(timer)
  }, [token, endSession])

  // The cart keeps a snapshot of name/price/image for display. The backend re-prices everything
  // (POST /api/cart/quote and checkout), so these values are never trusted for totals.
  // Returns the quantity actually in the cart, which is capped at the known stock.
  function addToCart(product, quantity = 1) {
    if (!product.isInStock) {
      return 0
    }

    const existing = cart.find((item) => item.productId === product.id)
    const nextQuantity = Math.min((existing?.quantity ?? 0) + quantity, product.stockQuantity)

    setCart((current) => {
      const snapshot = {
        productId: product.id,
        productName: product.name,
        quantity: nextQuantity,
        price: product.finalPrice,
        originalPrice: product.price,
        imageUrl: product.primaryImageUrl,
        maxQuantity: product.stockQuantity,
      }
      return current.some((item) => item.productId === product.id)
        ? current.map((item) => (item.productId === product.id ? snapshot : item))
        : [...current, snapshot]
    })

    return nextQuantity
  }

  function changeQuantity(productId, delta) {
    setCart((current) =>
      current
        .map((item) => {
          if (item.productId !== productId) {
            return item
          }
          const max = item.maxQuantity ?? Infinity
          return { ...item, quantity: Math.min(max, Math.max(0, item.quantity + delta)) }
        })
        .filter((item) => item.quantity > 0),
    )
  }

  // Refreshes the display snapshot from a backend quote (current names, prices, stock, images).
  const syncCartWithQuote = useCallback((lines) => {
    const byId = new Map(lines.map((line) => [line.productId, line]))
    setCart((current) => current.map((item) => {
      const line = byId.get(item.productId)
      if (!line || line.issue === 'Unavailable') {
        return item
      }
      return {
        ...item,
        productName: line.productName,
        price: line.finalUnitPrice,
        originalPrice: line.unitPrice,
        imageUrl: line.imageUrl,
        maxQuantity: line.availableStock,
      }
    }))
  }, [])

  function removeFromCart(productId) {
    setCart((current) => current.filter((item) => item.productId !== productId))
  }

  function clearCart() {
    setCart([])
  }

  function signIn(data) {
    setSession({
      token: data.token,
      user: { email: data.email, displayName: data.displayName, roles: data.roles ?? [] },
    })
  }

  const subtotal = useMemo(
    () => cart.reduce((sum, item) => sum + item.price * item.quantity, 0),
    [cart],
  )

  const itemCount = useMemo(
    () => cart.reduce((sum, item) => sum + item.quantity, 0),
    [cart],
  )

  // UI hints only; the API enforces roles on every endpoint.
  const isAdmin = Boolean(user?.roles?.includes('Admin'))
  const isCustomer = Boolean(user?.roles?.includes('Customer'))

  const value = {
    cart,
    token,
    user,
    isAdmin,
    isCustomer,
    subtotal,
    itemCount,
    addToCart,
    changeQuantity,
    syncCartWithQuote,
    removeFromCart,
    clearCart,
    signIn,
    logout,
  }

  return <StoreContext value={value}>{children}</StoreContext>
}

export function useStore() {
  return useContext(StoreContext)
}
