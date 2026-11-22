import { useCallback, useEffect, useState } from 'react'
import { apiRequest } from './api'

/**
 * Loads data with GET and tracks loading/error state.
 *   const { data, error, loading, reload, setData } = useApiQuery('/api/products', { token })
 *
 * Each response is stored together with the request it answers. When the path changes, the old
 * response simply stops matching, so "loading" is derived instead of reset inside the effect,
 * and late responses from an earlier request are ignored.
 */
export function useApiQuery(path, { token, enabled = true } = {}) {
  const [reloadCount, setReloadCount] = useState(0)
  const [result, setResult] = useState({ key: null, data: undefined, error: null })
  const key = enabled && path ? `${path}|${token ?? ''}|${reloadCount}` : null

  useEffect(() => {
    if (!key) {
      return undefined
    }

    let ignore = false
    apiRequest(path, { token })
      .then((data) => !ignore && setResult({ key, data, error: null }))
      .catch((error) => !ignore && setResult({ key, data: undefined, error }))

    return () => {
      ignore = true
    }
  }, [key, path, token])

  const isCurrent = key !== null && result.key === key
  const reload = useCallback(() => setReloadCount((count) => count + 1), [])
  // Lets a page update the cached data after a create/update/delete without refetching.
  const setData = useCallback((updater) => {
    setResult((current) => ({ ...current, data: typeof updater === 'function' ? updater(current.data) : updater }))
  }, [])

  return {
    data: isCurrent ? result.data : undefined,
    error: isCurrent ? result.error : null,
    loading: key !== null && !isCurrent,
    reload,
    setData,
  }
}
