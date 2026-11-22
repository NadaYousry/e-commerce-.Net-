import { useEffect, useState } from 'react'
import { formatDate, formatPrice, toQueryString } from '../api'
import AdminLayout from '../components/AdminLayout'
import { PaymentBadge, StatusBadge } from '../components/OrderParts'
import { EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { ORDER_STATUSES, STATUS_LABELS } from '../orderStatus'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

function AdminOrders() {
  const { token } = useStore()
  const { search: locationSearch, navigate } = useRouter()
  const [status, setStatus] = useState(() => new URLSearchParams(locationSearch).get('status') ?? '')
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 300)
    return () => clearTimeout(timer)
  }, [search])

  const { data: orders, error, reload } = useApiQuery(`/api/admin/orders${toQueryString({ status, search: debouncedSearch })}`, { token })

  return (
    <>
      <div className="page-header">
        <div>
          <h1>Orders</h1>
          <p className="muted">Every order in the store. Open one to update its delivery status.</p>
        </div>
      </div>

      <div className="chip-list" role="group" aria-label="Filter by status">
        <button type="button" className="chip" aria-pressed={!status} onClick={() => setStatus('')}>All</button>
        {ORDER_STATUSES.map((value) => (
          <button key={value} type="button" className="chip" aria-pressed={status === value} onClick={() => setStatus(value)}>
            {STATUS_LABELS[value]}
          </button>
        ))}
      </div>

      {error ? (
        <ErrorState message={error.message} onRetry={reload} />
      ) : (
        <section className="card card-flush">
          <div className="toolbar">
            <label className="input-with-icon">
              <span className="sr-only">Search orders</span>
              <Icon name="search" size={18} />
              <input className="input" type="search" placeholder="Order #, customer name or email" value={search} onChange={(event) => setSearch(event.target.value)} />
            </label>
          </div>

          {orders?.length === 0 ? (
            <EmptyState icon="clipboard" title={status || debouncedSearch ? 'No orders match' : 'No orders yet'}>
              {status || debouncedSearch ? 'Try another status or search term.' : 'Orders placed by customers will appear here.'}
            </EmptyState>
          ) : (
            <div className="table-scroll">
              <table className="table">
                <thead>
                  <tr>
                    <th>Order</th>
                    <th>Customer</th>
                    <th>Status</th>
                    <th>Payment</th>
                    <th className="num">Items</th>
                    <th className="num">Total</th>
                  </tr>
                </thead>
                <tbody>
                  {!orders ? (
                    Array.from({ length: 5 }, (_, row) => (
                      <tr key={row} aria-hidden="true">{Array.from({ length: 6 }, (_, cell) => <td key={cell}><Skeleton width={cell === 1 ? 160 : 70} /></td>)}</tr>
                    ))
                  ) : orders.map((order) => (
                    <tr key={order.id} className="clickable-row" onClick={() => navigate(`/admin/orders/${order.id}`)}>
                      <td>
                        <Link to={`/admin/orders/${order.id}`} className="link" onClick={(event) => event.stopPropagation()}><strong>#{order.id}</strong></Link>
                        <span className="subtle" style={{ display: 'block' }}>{formatDate(order.createdAtUtc)}</span>
                      </td>
                      <td>
                        <strong style={{ display: 'block', fontWeight: 550 }}>{order.customer.displayName}</strong>
                        <span className="muted">{order.customer.email}</span>
                      </td>
                      <td><StatusBadge status={order.orderStatus} /></td>
                      <td><PaymentBadge status={order.paymentStatus} method={order.paymentMethod} /></td>
                      <td className="num">{order.itemCount}</td>
                      <td className="num"><strong>{formatPrice(order.total)}</strong></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
    </>
  )
}

function AdminOrdersPage() {
  return (
    <AdminLayout>
      <div className="page">
        <AdminOrders />
      </div>
    </AdminLayout>
  )
}

export default AdminOrdersPage
