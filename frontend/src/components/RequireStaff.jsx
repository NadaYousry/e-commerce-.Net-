import { useEffect } from 'react'
import { STAFF_ROLES } from '../roles'
import { useRouter } from '../router'
import { useStore } from '../store'
import { PageLoader } from './ui/Feedback'

/**
 * UI guard only: it keeps customers and guests out of the dashboard, and editors out of admin-only
 * sections (users). The real protection is the [Authorize(Roles = ...)] on every API endpoint.
 */
function RequireStaff({ roles = STAFF_ROLES, children }) {
  const { user, isStaff } = useStore()
  const { pathname, navigate } = useRouter()
  const allowed = Boolean(user?.roles?.some((role) => roles.includes(role)))

  useEffect(() => {
    if (!user) {
      navigate(`/login?redirect=${encodeURIComponent(pathname)}`, { replace: true })
    } else if (!isStaff) {
      navigate('/', { replace: true })
    } else if (!allowed) {
      // Staff without access to this section go back to their own overview.
      navigate('/admin', { replace: true })
    }
  }, [user, isStaff, allowed, pathname, navigate])

  if (!user || !allowed) {
    return <PageLoader label="Redirecting…" />
  }

  return children
}

export default RequireStaff
