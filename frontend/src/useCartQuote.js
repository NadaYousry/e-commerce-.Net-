import { useCallback, useEffect, useState } from 'react'
import { apiRequest } from './api'
import { useStore } from './store'

/**
 * Asks the backend to price the browser cart (POST /api/cart/quote).
 * The cart page and checkout display these numbers, never totals calculated in the browser.
 * Re-runs whenever a product or quantity in the cart changes.
 */
export function useCartQuote() {
  const { cart, syncCartWithQuote } = useStore()
  const [reloadCount, setReloadCount] = useState(0)
  const [result, setResult] = useState({ key: null, quote: null, error: '' })

  // Only product ids and quantities matter for pricing; display fields don't trigger a refetch.
  const cartKey = cart.map((item) => `${item.productId}:${item.quantity}`).join(',')
  const requestKey = cartKey ? `${cartKey}|${reloadCount}` : null

  useEffect(() => {
    if (!requestKey) {
      return undefined
    }

    let ignore = false
    const items = cartKey.split(',').map((pair) => {
      const [productId, quantity] = pair.split(':').map(Number)
      return { productId, quantity }
    })

    apiRequest('/api/cart/quote', { method: 'POST', body: { items } })
      .then((quote) => {
        if (!ignore) {
          setResult({ key: requestKey, quote, error: '' })
          syncCartWithQuote(quote.lines)
        }
      })
      .catch((error) => !ignore && setResult({ key: requestKey, quote: null, error: error.message }))

    return () => {
      ignore = true
    }
  }, [requestKey, cartKey, syncCartWithQuote])

  const isCurrent = requestKey !== null && result.key === requestKey
  const reload = useCallback(() => setReloadCount((count) => count + 1), [])

  return {
    // Keep showing the previous quote while a new one loads, so totals don't flicker on +/-.
    quote: requestKey ? result.quote : null,
    loading: requestKey !== null && !isCurrent,
    error: isCurrent ? result.error : '',
    reload,
  }
}
