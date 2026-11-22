import { formatDate, formatPrice } from '../api'
import { PaymentBadge, StatusBadge } from '../components/OrderParts'
import { EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import ProductImage from '../components/ui/ProductImage'
import { Link } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

function OrdersPage() {
  const { token, user } = useStore()
  const { data: orders, error, reload } = useApiQuery(user ? '/api/orders' : null, { token })

  if (!user) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="lock" title="Sign in to see your orders" action={<Link to="/login?redirect=/orders" className="btn">Sign in</Link>} />
        </div>
      </div>
    )
  }

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Your orders</h1>
          <p className="muted">Track deliveries and review past purchases.</p>
        </div>
      </div>

      {error ? (
        <ErrorState message={error.message} onRetry={reload} />
      ) : !orders ? (
        <div className="order-list" aria-busy="true">
          {Array.from({ length: 3 }, (_, index) => (
            <div key={index} className="order-card"><Skeleton width={64} height={64} radius={12} /><Skeleton height={40} /><Skeleton width={80} /></div>
          ))}
        </div>
      ) : orders.length === 0 ? (
        <div className="card">
          <EmptyState icon="package" title="No orders yet" action={<Link to="/" className="btn">Start shopping</Link>}>
            When you place an order, you can follow its delivery here.
          </EmptyState>
        </div>
      ) : (
        <div className="order-list">
          {orders.map((order) => (
            <Link key={order.id} to={`/orders/${order.id}`} className="order-card">
              <ProductImage src={order.firstItemImageUrl} className="order-card-thumb" iconSize={20} />
              <div className="order-card-body">
                <div className="row">
                  <strong>Order #{order.id}</strong>
                  <StatusBadge status={order.orderStatus} />
                  <PaymentBadge status={order.paymentStatus} method={order.paymentMethod} />
                </div>
                <span className="muted">
                  {order.firstItemName} · {order.itemCount} {order.itemCount === 1 ? 'item' : 'items'} · {formatDate(order.createdAtUtc)}
                </span>
              </div>
              <div className="order-card-total">
                <strong>{formatPrice(order.total)}</strong>
                <Icon name="chevronRight" size={18} />
              </div>
            </Link>
          ))}
        </div>
      )}
    </div>
  )
}

export default OrdersPage
