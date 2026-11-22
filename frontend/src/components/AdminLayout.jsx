import { useState } from 'react'
import { STORE_NAME } from '../config'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import RequireAdmin from './RequireAdmin'
import Icon from './ui/Icon'

const SECTIONS = [
  { to: '/admin', label: 'Overview', icon: 'grid', matches: (pathname) => pathname === '/admin' },
  { to: '/admin/products', label: 'Products', icon: 'box', matches: (pathname) => pathname.startsWith('/admin/products') },
  { to: '/admin/categories', label: 'Categories', icon: 'tag', matches: (pathname) => pathname.startsWith('/admin/categories') },
  { to: '/admin/orders', label: 'Orders', icon: 'clipboard', matches: (pathname) => pathname.startsWith('/admin/orders') },
  { to: '/admin/users', label: 'Users', icon: 'users', matches: (pathname) => pathname.startsWith('/admin/users') },
]

/** The admin experience: its own sidebar shell, no storefront header or navigation. */
function AdminLayout({ children }) {
  const { pathname, navigate } = useRouter()
  const { user, logout } = useStore()
  const [navOpen, setNavOpen] = useState(false)

  function handleLogout() {
    logout()
    navigate('/')
  }

  return (
    <RequireAdmin>
      <div className={navOpen ? 'admin-shell nav-open' : 'admin-shell'}>
        <a href="#main" className="skip-link">Skip to content</a>
        <aside className="admin-sidebar" aria-label="Admin">
          <Link to="/admin" className="brand" onClick={() => setNavOpen(false)}>
            {STORE_NAME}<span className="brand-mark" aria-hidden="true" />
          </Link>
          <span className="eyebrow">Admin dashboard</span>
          <nav className="admin-nav" aria-label="Dashboard sections">
            {SECTIONS.map((section) => {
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
    </RequireAdmin>
  )
}

export default AdminLayout
