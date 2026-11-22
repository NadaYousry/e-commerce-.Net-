import { STORE_NAME } from '../config'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import Icon from './ui/Icon'

const CURRENT_YEAR = new Date().getFullYear()

function Layout({ children }) {
  const { user, itemCount, logout } = useStore()
  const { pathname, navigate } = useRouter()

  function navClass(isActive) {
    return isActive ? 'nav-link active' : 'nav-link'
  }

  async function handleLogout() {
    await logout()
    navigate('/')
  }

  return (
    <div className="store-shell">
      <a href="#main" className="skip-link">Skip to content</a>
      <header className="store-header">
        <div className="container store-header-inner">
          <Link to="/" className="brand" aria-label={`${STORE_NAME} home`}>
            {STORE_NAME}<span className="brand-mark" aria-hidden="true" />
          </Link>

          <nav className="store-nav" aria-label="Main">
            <Link to="/" className={navClass(pathname === '/' || pathname.startsWith('/products'))}>
              <Icon name="home" size={17} /><span className="nav-label">Shop</span>
            </Link>
            {user && (
              <Link to="/orders" className={navClass(pathname.startsWith('/orders'))}>
                <Icon name="clipboard" size={17} /><span className="nav-label">Orders</span>
              </Link>
            )}
            <Link to="/cart" className={navClass(pathname === '/cart')} aria-label={`Cart, ${itemCount} items`}>
              <Icon name="bag" size={17} /><span className="nav-label">Cart</span>
              {itemCount > 0 && <span className="count-badge">{itemCount}</span>}
            </Link>
            {user ? (
              <>
                <span className="user-chip">
                  <span className="avatar" aria-hidden="true">{user.displayName.charAt(0)}</span>
                  <span>{user.displayName}</span>
                </span>
                <button type="button" className="nav-link" onClick={handleLogout} aria-label="Sign out">
                  <Icon name="logout" size={17} />
                </button>
              </>
            ) : (
              <Link to="/login" className={navClass(pathname === '/login' || pathname === '/register')}>
                <Icon name="user" size={17} /><span className="nav-label">Sign in</span>
              </Link>
            )}
          </nav>
        </div>
      </header>

      <main id="main" className="store-main" tabIndex={-1}>
        <div className="container">{children}</div>
      </main>

      <footer className="store-footer">
        <div className="container">
          <span>© {CURRENT_YEAR} {STORE_NAME}</span>
          <span>Prices in EGP · Secure checkout</span>
        </div>
      </footer>
    </div>
  )
}

export default Layout
