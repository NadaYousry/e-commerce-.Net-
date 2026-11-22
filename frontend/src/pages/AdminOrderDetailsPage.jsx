import { useState } from 'react'
import { apiRequest, formatDate } from '../api'
import AdminLayout from '../components/AdminLayout'
import { AddressBlock, DeliveryTracker, OrderItems, OrderTotals, PaymentAttempts, PaymentBadge, StatusBadge } from '../components/OrderParts'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { Alert, ErrorState, PageLoader } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { useToast } from '../components/ui/Toast'
import { PAYMENT_METHOD_LABELS, STATUS_LABELS } from '../orderStatus'
import { Link } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

function StatusControl({ order, onUpdated }) {
  const { token } = useStore()
  const confirm = useConfirm()
  const toast = useToast()
  const [next, setNext] = useState(order.nextStatuses.find((status) => status !== 'Cancelled') ?? order.nextStatuses[0] ?? '')

  if (order.nextStatuses.length === 0) {
    return <Alert>This order is {STATUS_LABELS[order.orderStatus].toLowerCase()}. No further status changes are possible.</Alert>
  }

  async function handleUpdate() {
    const cancelling = next === 'Cancelled'
    let updated
    const done = await confirm({
      title: cancelling ? `Cancel order #${order.id}?` : `Mark order #${order.id} as ${STATUS_LABELS[next].toLowerCase()}?`,
      message: cancelling
        ? 'Reserved stock is returned and any card payment is refunded. The customer sees the cancellation in their order tracker. This can’t be undone.'
        : `The customer’s delivery tracker will show “${STATUS_LABELS[next]}”.`,
      confirmLabel: cancelling ? 'Cancel order' : `Mark as ${STATUS_LABELS[next].toLowerCase()}`,
      cancelLabel: cancelling ? 'Keep order' : 'Cancel',
      busyLabel: 'Updating…',
      tone: cancelling ? 'danger' : undefined,
      icon: cancelling ? 'xCircle' : 'truck',
      action: async () => {
        updated = await apiRequest(`/api/admin/orders/${order.id}/status`, { method: 'PUT', token, body: { status: next } })
      },
    })
    if (done) {
      onUpdated(updated)
      toast.success(`Order #${order.id} is now ${STATUS_LABELS[updated.orderStatus].toLowerCase()}.`)
    }
  }

  return (
    <div className="stack-sm">
      <label className="form-field">
        <span>Move to</span>
        {/* Only the transitions the server allows from the current status are offered. */}
        <select className="input" value={next} onChange={(event) => setNext(event.target.value)}>
          {order.nextStatuses.map((status) => <option key={status} value={status}>{STATUS_LABELS[status]}</option>)}
        </select>
      </label>
      <button type="button" className={next === 'Cancelled' ? 'btn btn-danger' : 'btn'} onClick={handleUpdate}>
        Update status
      </button>
    </div>
  )
}

function AdminOrderDetailsPage({ orderId }) {
  const { token } = useStore()
  const { data: order, error, reload, setData } = useApiQuery(`/api/admin/orders/${orderId}`, { token })

  let content
  if (error) {
    content = <ErrorState title={error.status === 404 ? 'Order not found' : undefined} message={error.message} onRetry={error.status === 404 ? undefined : reload} />
  } else if (!order) {
    content = <PageLoader label="Loading order…" />
  } else {
    content = (
      <>
        <div className="page-header">
          <div>
            <h1>Order #{order.id}</h1>
            <p className="muted">Placed {formatDate(order.createdAtUtc)} by {order.customer.displayName}</p>
          </div>
          <div className="row">
            <StatusBadge status={order.orderStatus} />
            <PaymentBadge status={order.paymentStatus} method={order.paymentMethod} />
          </div>
        </div>

        <div className="split-layout">
          <div className="stack">
            <section className="card stack">
              <h3>Delivery progress</h3>
              <DeliveryTracker order={order} />
            </section>
            <section className="card stack">
              <h3>Items</h3>
              <OrderItems items={order.items} linkProducts={false} />
              <hr className="divider" />
              <OrderTotals totals={order} />
            </section>
          </div>

          <aside className="sticky-aside">
            <section className="card stack">
              <h3>Update status</h3>
              <StatusControl key={order.orderStatus} order={order} onUpdated={setData} />
            </section>
            <section className="card stack">
              <h3>Customer</h3>
              <div className="stack-sm">
                <strong>{order.customer.displayName}</strong>
                <span className="muted">{order.customer.email}</span>
              </div>
              <hr className="divider" />
              <AddressBlock order={order} />
            </section>
            <section className="card stack">
              <div className="row-between">
                <h3>Payment</h3>
                <span className="muted">{PAYMENT_METHOD_LABELS[order.paymentMethod]}</span>
              </div>
              <PaymentAttempts payments={order.payments} />
            </section>
          </aside>
        </div>
      </>
    )
  }

  return (
    <AdminLayout>
      <div className="page">
        <Link to="/admin/orders" className="back-link"><Icon name="arrowLeft" size={16} /> Orders</Link>
        {content}
      </div>
    </AdminLayout>
  )
}

export default AdminOrderDetailsPage
