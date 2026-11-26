import { useState } from 'react'
import { STORE_NAME } from '../config'
import { STAFF_ROLES } from '../roles'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import RequireStaff from './RequireStaff'
import Icon from './ui/Icon'

// `roles`: who sees the section in the sidebar and may open its pages. Editors manage the catalog and orders;
// users are admin-only (the API enforces the same split).
const SECTIONS = [
  { to: '/admin', label: 'Overview', icon: 'grid', roles: STAFF_ROLES, matches: (pathname) => pathname === '/admin' },
  { to: '/admin/products', label: 'Products', icon: 'box', roles: STAFF_ROLES, matches: (pathname) => pathname.startsWith('/admin/products') },
  { to: '/admin/categories', label: 'Categories', icon: 'tag', roles: STAFF_ROLES, matches: (pathname) => pathname.startsWith('/admin/categories') },
  { to: '/admin/orders', label: 'Orders', icon: 'clipboard', roles: STAFF_ROLES, matches: (pathname) => pathname.startsWith('/admin/orders') },
  { to: '/admin/users', label: 'Users', icon: 'users', roles: ['Admin'], matches: (pathname) => pathname.startsWith('/admin/users') },
]

/** The staff experience (admins and editors): its own sidebar shell, no storefront header or navigation. */
function AdminLayout({ children }) {
  const { pathname, navigate } = useRouter()
  const { user, isAdmin, logout } = useStore()
  const [navOpen, setNavOpen] = useState(false)
  const pageRoles = SECTIONS.find((section) => section.matches(pathname))?.roles ?? ['Admin']
  const visibleSections = SECTIONS.filter((section) => user?.roles?.some((role) => section.roles.includes(role)))

  function handleLogout() {
    logout()
    navigate('/')
  }

  return (
    <RequireStaff roles={pageRoles}>
      <div className={navOpen ? 'admin-shell nav-open' : 'admin-shell'}>
        <a href="#main" className="skip-link">Skip to content</a>
        <aside className="admin-sidebar" aria-label="Dashboard">
          <Link to="/admin" className="brand" onClick={() => setNavOpen(false)}>
            {STORE_NAME}<span className="brand-mark" aria-hidden="true" />
          </Link>
          <span className="eyebrow">{isAdmin ? 'Admin dashboard' : 'Editor dashboard'}</span>
          <nav className="admin-nav" aria-label="Dashboard sections">
            {visibleSections.map((section) => {
              const isActive = section.matches(pathname)
              return (
                <Link
                  key={section.to}
                  to={section.to}
                  className={isActive ? 'active' : undefined}
                  aria-current={isActive ? 'page' : undefined}
                  onClick={() => setNavOpen(false)}
                >
                  <Icon name={section.icon} size={18} /> {section.label}
                </Link>
              )
            })}
          </nav>

          <div className="admin-sidebar-footer">
            <span className="user-chip">
              <span className="avatar" aria-hidden="true">{user?.displayName?.charAt(0)}</span>
              <span>{user?.displayName}</span>
            </span>
            <button type="button" className="btn btn-sm" onClick={handleLogout}>
              <Icon name="logout" size={15} /> Sign out
            </button>
          </div>
        </aside>

        {navOpen && <div className="admin-scrim" onClick={() => setNavOpen(false)} aria-hidden="true" />}

        <div>
          <header className="admin-topbar">
            <button type="button" className="btn btn-ghost btn-icon" onClick={() => setNavOpen(true)} aria-label="Open navigation" aria-expanded={navOpen}>
              <Icon name="menu" size={20} />
            </button>
            <span className="brand">{STORE_NAME}</span>
          </header>
          <main id="main" className="admin-main" tabIndex={-1}>{children}</main>
        </div>
      </div>
    </RequireStaff>
  )
}

export default AdminLayout
