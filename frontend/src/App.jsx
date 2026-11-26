import { useEffect } from 'react'
import Layout from './components/Layout'
import { EmptyState, PageLoader } from './components/ui/Feedback'
import AdminCategoriesPage from './pages/AdminCategoriesPage'
import AdminOrderDetailsPage from './pages/AdminOrderDetailsPage'
import AdminOrdersPage from './pages/AdminOrdersPage'
import AdminOverviewPage from './pages/AdminOverviewPage'
import AdminProductFormPage from './pages/AdminProductFormPage'
import AdminProductsPage from './pages/AdminProductsPage'
import AdminUserFormPage from './pages/AdminUserFormPage'
import AdminUsersPage from './pages/AdminUsersPage'
import AuthPage from './pages/AuthPage'
import CartPage from './pages/CartPage'
import ChangePasswordPage from './pages/ChangePasswordPage'
import CheckoutPage from './pages/CheckoutPage'
import HomePage from './pages/HomePage'
import OrderDetailsPage from './pages/OrderDetailsPage'
import OrdersPage from './pages/OrdersPage'
import PaymentResultPage from './pages/PaymentResultPage'
import ProductDetailsPage from './pages/ProductDetailsPage'
import SetPasswordPage from './pages/SetPasswordPage'
import { Link, useRouter } from './router'
import { useStore } from './store'

// Dashboard pages (admins and editors) render their own AdminLayout (sidebar shell); never the storefront layout.
function renderAdminPage(pathname) {
  const editMatch = pathname.match(/^\/admin\/products\/(\d+)\/edit\/?$/)
  if (editMatch) {
    return <AdminProductFormPage key={editMatch[1]} productId={editMatch[1]} />
  }

  const orderMatch = pathname.match(/^\/admin\/orders\/(\d+)\/?$/)
  if (orderMatch) {
    return <AdminOrderDetailsPage key={orderMatch[1]} orderId={orderMatch[1]} />
  }

  switch (pathname.replace(/\/$/, '')) {
    case '/admin':
      return <AdminOverviewPage />
    case '/admin/orders':
      return <AdminOrdersPage />
    case '/admin/products':
      return <AdminProductsPage />
    case '/admin/products/new':
      return <AdminProductFormPage key="new" />
    case '/admin/categories':
      return <AdminCategoriesPage />
    case '/admin/users':
      return <AdminUsersPage />
    case '/admin/users/new':
      return <AdminUserFormPage />
    default:
      return null
  }
}

function renderStorePage(pathname) {
  const productMatch = pathname.match(/^\/products\/(\d+)\/?$/)
  if (productMatch) {
    return <ProductDetailsPage key={productMatch[1]} productId={productMatch[1]} />
  }

  const orderMatch = pathname.match(/^\/orders\/(\d+)\/?$/)
  if (orderMatch) {
    return <OrderDetailsPage key={orderMatch[1]} orderId={orderMatch[1]} />
  }

  const paymentMatch = pathname.match(/^\/orders\/(\d+)\/payment\/?$/)
  if (paymentMatch) {
    return <PaymentResultPage key={paymentMatch[1]} orderId={paymentMatch[1]} />
  }

  switch (pathname) {
    case '/':
      return <HomePage />
    case '/orders':
      return <OrdersPage />
    case '/cart':
      return <CartPage />
    case '/checkout':
      return <CheckoutPage />
    case '/login':
      return <AuthPage key="login" mode="login" />
    case '/register':
      return <AuthPage key="register" mode="register" />
    default:
      return null
  }
}

function NotFound() {
  return (
    <div className="page">
      <div className="card">
        <EmptyState icon="search" title="Page not found" action={<Link to="/" className="btn">Back to the shop</Link>}>
          The page you’re looking for doesn’t exist or has moved.
        </EmptyState>
      </div>
    </div>
  )
}

function Redirect({ to }) {
  const { navigate } = useRouter()
  useEffect(() => {
    navigate(to, { replace: true })
  }, [to, navigate])
  return <PageLoader label="Redirecting…" />
}

function App() {
  const { pathname } = useRouter()
  const { isStaff, user } = useStore()

  // The link from a staff invitation email. Works signed out, and replaces any current session on success.
  if (pathname.replace(/\/$/, '') === '/set-password') {
    return <SetPasswordPage />
  }

  // A temporary password must be replaced first. The URL is kept, so the requested page opens right after.
  if (user?.mustChangePassword) {
    return <ChangePasswordPage />
  }

  if (pathname.startsWith('/admin')) {
    // Customers, guests, and editors on admin-only pages are sent away by RequireStaff inside AdminLayout (the API also returns 403).
    return renderAdminPage(pathname) ?? <Layout><NotFound /></Layout>
  }

  // Staff (admins, editors) get the dashboard only, never the storefront (the API also refuses them checkout).
  if (isStaff) {
    return <Redirect to="/admin" />
  }

  return <Layout>{renderStorePage(pathname) ?? <NotFound />}</Layout>
}

export default App
