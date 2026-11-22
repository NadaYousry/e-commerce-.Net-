import Layout from './components/Layout'
import { EmptyState } from './components/ui/Feedback'
import AdminCategoriesPage from './pages/AdminCategoriesPage'
import AdminProductFormPage from './pages/AdminProductFormPage'
import AdminProductsPage from './pages/AdminProductsPage'
import AdminUserFormPage from './pages/AdminUserFormPage'
import AdminUsersPage from './pages/AdminUsersPage'
import AuthPage from './pages/AuthPage'
import CartPage from './pages/CartPage'
import CheckoutPage from './pages/CheckoutPage'
import HomePage from './pages/HomePage'
import OrderDetailsPage from './pages/OrderDetailsPage'
import OrdersPage from './pages/OrdersPage'
import ProductDetailsPage from './pages/ProductDetailsPage'
import { Link, useRouter } from './router'

// Admin pages render their own AdminLayout (sidebar shell); they are never wrapped in the storefront layout.
function renderAdminPage(pathname) {
  const editMatch = pathname.match(/^\/admin\/products\/(\d+)\/edit\/?$/)
  if (editMatch) {
    return <AdminProductFormPage key={editMatch[1]} productId={editMatch[1]} />
  }

  switch (pathname.replace(/\/$/, '')) {
    case '/admin':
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

function App() {
  const { pathname } = useRouter()

  if (pathname.startsWith('/admin')) {
    return renderAdminPage(pathname) ?? <Layout><NotFound /></Layout>
  }

  return <Layout>{renderStorePage(pathname) ?? <NotFound />}</Layout>
}

export default App
