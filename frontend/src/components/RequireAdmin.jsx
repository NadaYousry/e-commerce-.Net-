import { useEffect } from 'react'
import { useRouter } from '../router'
import { useStore } from '../store'
import { PageLoader } from './ui/Feedback'

/**
 * UI guard only: it keeps customers and guests out of admin screens.
 * The real protection is [Authorize(Roles = "Admin")] on every admin API endpoint.
 */
function RequireAdmin({ children }) {
  const { user, isAdmin } = useStore()
  const { pathname, navigate } = useRouter()

  useEffect(() => {
    if (!user) {
      navigate(`/login?redirect=${encodeURIComponent(pathname)}`, { replace: true })
    } else if (!isAdmin) {
      navigate('/', { replace: true })
    }
  }, [user, isAdmin, pathname, navigate])

  if (!user || !isAdmin) {
    return <PageLoader label="Redirecting…" />
  }

  return children
}

export default RequireAdmin
