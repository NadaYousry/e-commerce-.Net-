import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'

const StoreContext = createContext(null)

function readJson(key, fallback) {
  const raw = localStorage.getItem(key)
  return raw ? JSON.parse(raw) : fallback
}

export function StoreProvider({ children }) {
  const [cart, setCart] = useState(() => readJson('cart', []))
  const [token, setToken] = useState(localStorage.getItem('token') ?? '')
  const [user, setUser] = useState(() => readJson('user', null))

  useEffect(() => {
    localStorage.setItem('cart', JSON.stringify(cart))
  }, [cart])

  useEffect(() => {
    localStorage.setItem('token', token)
  }, [token])

  useEffect(() => {
    localStorage.setItem('user', JSON.stringify(user))
  }, [user])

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
    setToken(data.token)
    setUser({ email: data.email, displayName: data.displayName, roles: data.roles ?? [] })
  }

  function logout() {
    setToken('')
    setUser(null)
  }

  const subtotal = useMemo(
    () => cart.reduce((sum, item) => sum + item.price * item.quantity, 0),
    [cart],
  )

  const itemCount = useMemo(
    () => cart.reduce((sum, item) => sum + item.quantity, 0),
    [cart],
  )

  // UI hint only; the API enforces the Admin role on every admin endpoint.
  const isAdmin = Boolean(user?.roles?.includes('Admin'))

  const value = {
    cart,
    token,
    user,
    isAdmin,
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
