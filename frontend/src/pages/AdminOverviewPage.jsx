import { formatPrice, formatShortDate } from '../api'
import AdminLayout from '../components/AdminLayout'
import { PaymentBadge, StatusBadge } from '../components/OrderParts'
import { EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { ORDER_STATUSES, STATUS_LABELS } from '../orderStatus'
import { Link } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

function StatTile({ label, value, hint, icon, to }) {
  const body = (
    <>
      <span className="stat-icon" aria-hidden="true"><Icon name={icon} size={18} /></span>
      <span className="stat-label">{label}</span>
      <strong className="stat-value">{value}</strong>
      {hint && <span className="stat-hint">{hint}</span>}
    </>
  )
  return to ? <Link to={to} className="card stat-tile is-link">{body}</Link> : <div className="card stat-tile">{body}</div>
}

/** Orders per status as a labelled bar list: one hue (it's one measure), the count written beside every bar. */
function StatusBars({ counts }) {
  const byStatus = Object.fromEntries(counts.map((item) => [item.status, item.count]))
  const max = Math.max(1, ...counts.map((item) => item.count))

  return (
    <ul className="bar-list" aria-label="Orders by status">
      {ORDER_STATUSES.map((status) => {
        const count = byStatus[status] ?? 0
        return (
          <li key={status}>
            <Link to={`/admin/orders?status=${status}`} className="bar-row" title={`${STATUS_LABELS[status]}: ${count} ${count === 1 ? 'order' : 'orders'}`}>
              <span className="bar-label">{STATUS_LABELS[status]}</span>
              <span className="bar-track" aria-hidden="true">
                {count > 0 && <span className="bar-fill" style={{ width: `${(count / max) * 100}%` }} />}
              </span>
              <span className="bar-value">{count}</span>
            </Link>
          </li>
        )
      })}
    </ul>
  )
}

function Overview() {
  const { token, user } = useStore()
  const { data: stats, error, reload } = useApiQuery('/api/admin/stats', { token })

  if (error) {
    return <ErrorState message={error.message} onRetry={reload} />
  }

  const openOrders = stats?.ordersByStatus
    .filter((item) => ['Pending', 'Confirmed', 'Preparing', 'Shipped', 'OutForDelivery'].includes(item.status))
    .reduce((sum, item) => sum + item.count, 0)

  return (
    <>
      <div className="page-header">
        <div>
          <span className="eyebrow">Overview</span>
          <h1>Welcome back, {user?.displayName}</h1>
          <p className="muted">Here’s how the store is doing.</p>
        </div>
        <Link to="/admin/products/new" className="btn"><Icon name="plus" size={16} /> Add product</Link>
      </div>

      <div className="stat-grid">
        {!stats ? (
          Array.from({ length: 4 }, (_, index) => <div key={index} className="card stat-tile"><Skeleton width={90} /><Skeleton width={120} height={30} /></div>)
        ) : (
          <>
            <StatTile icon="trendingUp" label="Revenue" value={formatPrice(stats.revenue)} hint="Paid orders, refunds excluded" />
            <StatTile icon="clipboard" label="Orders" value={stats.orderCount} hint={`${openOrders} in progress`} to="/admin/orders" />
            <StatTile icon="users" label="Customers" value={stats.customerCount} to="/admin/users?role=Customer" />
            <StatTile
              icon="box"
              label="Active products"
              value={stats.activeProductCount}
              hint={stats.outOfStockCount > 0 ? `${stats.outOfStockCount} out of stock` : `${stats.categoryCount} categories`}
              to="/admin/products"
            />
          </>
        )}
      </div>

      <div className="split-layout">
        <section className="card card-flush">
          <div className="card-header" style={{ padding: '20px 20px 0' }}>
            <h3>Recent orders</h3>
            <Link to="/admin/orders" className="link">View all</Link>
          </div>
          {!stats ? (
            <div className="stack" style={{ padding: 20 }}><Skeleton /><Skeleton /><Skeleton /></div>
          ) : stats.recentOrders.length === 0 ? (
            <EmptyState icon="clipboard" title="No orders yet">New orders will show up here.</EmptyState>
          ) : (
            <div className="table-scroll">
              <table className="table">
                <thead><tr><th>Order</th><th>Customer</th><th>Status</th><th>Payment</th><th className="num">Total</th></tr></thead>
                <tbody>
                  {stats.recentOrders.map((order) => (
                    <tr key={order.id}>
                      <td><Link to={`/admin/orders/${order.id}`} className="link"><strong>#{order.id}</strong></Link><span className="subtle" style={{ display: 'block' }}>{formatShortDate(order.createdAtUtc)}</span></td>
                      <td>{order.customer.displayName}</td>
                      <td><StatusBadge status={order.orderStatus} /></td>
                      <td><PaymentBadge status={order.paymentStatus} method={order.paymentMethod} /></td>
                      <td className="num"><strong>{formatPrice(order.total)}</strong></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <aside className="sticky-aside">
          <section className="card stack">
            <h3>Orders by status</h3>
            {stats ? <StatusBars counts={stats.ordersByStatus} /> : <Skeleton height={160} />}
          </section>
          <section className="card stack">
            <h3>Low stock</h3>
            {!stats ? (
              <Skeleton height={80} />
            ) : stats.lowStock.length === 0 ? (
              <p className="muted">Everything is well stocked.</p>
            ) : (
              <ul className="low-stock">
                {stats.lowStock.map((product) => (
                  <li key={product.id}>
                    <Link to={`/admin/products/${product.id}/edit`} className="link">{product.name}</Link>
                    <span className={product.stockQuantity === 0 ? 'badge badge-danger' : 'badge badge-warning'}>
                      <Icon name="alert" size={12} /> {product.stockQuantity === 0 ? 'Out of stock' : `${product.stockQuantity} left`}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </aside>
      </div>
    </>
  )
}

function AdminOverviewPage() {
  return (
    <AdminLayout>
      <div className="page">
        <Overview />
      </div>
    </AdminLayout>
  )
}

export default AdminOverviewPage
