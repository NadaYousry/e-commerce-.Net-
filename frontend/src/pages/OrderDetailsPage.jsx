import { useState } from 'react'
import { apiRequest, formatDate, formatPrice } from '../api'
import { emptyCard, toCardPayload, withCardFieldErrors } from '../cardPayment'
import CardFields from '../components/CardFields'
import { AddressBlock, DeliveryTracker, OrderItems, OrderTotals, PaymentAttempts, PaymentBadge, StatusBadge } from '../components/OrderParts'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { Alert, EmptyState, ErrorState, PageLoader } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { useToast } from '../components/ui/Toast'
import { PAYMENT_METHOD_LABELS } from '../orderStatus'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'
import { useForm } from '../useForm'
import { validateCard } from '../validation'

const HEADLINES = {
  Confirmed: 'Thank you for your order',
  Preparing: 'We’re preparing your order',
  Shipped: 'Your order is on its way',
  OutForDelivery: 'Arriving today',
  Delivered: 'Delivered',
  Cancelled: 'Order cancelled',
}

function RetryPayment({ order, onPaid }) {
  const { token } = useStore()
  const toast = useToast()
  const form = useForm({ ...emptyCard, cardName: order.fullName }, validateCard)
  const [status, setStatus] = useState('')
  const [paying, setPaying] = useState(false)

  async function handleSubmit(event) {
    event.preventDefault()
    setStatus('')
    if (!form.validateAll(event.currentTarget)) {
      return
    }

    setPaying(true)
    try {
      const updated = await apiRequest(`/api/orders/${order.id}/payments`, { method: 'POST', token, body: { card: toCardPayload(form.values) } })
      onPaid(updated)
      if (updated.paymentStatus === 'Succeeded') {
        toast.success('Payment received. Your order is confirmed!')
      } else {
        const reason = updated.payments.at(-1)?.failureReason
        setStatus(`The payment didn’t go through. ${reason ?? ''} You can try another card.`)
      }
    } catch (error) {
      setStatus(form.applyServerError(withCardFieldErrors(error)))
    } finally {
      setPaying(false)
    }
  }

  return (
    <form className="form-grid" onSubmit={handleSubmit} noValidate>
      <CardFields form={form} onUseTestCard={(number) => form.handleChange({ target: { name: 'cardNumber', value: number, type: 'text' } })} />
      {status && <Alert tone="error">{status}</Alert>}
      <button type="submit" className="btn btn-lg" disabled={paying}>
        {paying && <span className="spinner" aria-hidden="true" />}
        {paying ? 'Processing payment…' : <><Icon name="lock" size={17} /> Pay {formatPrice(order.total)}</>}
      </button>
    </form>
  )
}

function OrderDetailsPage({ orderId }) {
  const { token, user } = useStore()
  const { search } = useRouter()
  const confirm = useConfirm()
  const toast = useToast()
  const { data: order, error, reload, setData: setOrder } = useApiQuery(user ? `/api/orders/${orderId}` : null, { token })
  const justPlaced = new URLSearchParams(search).get('placed') === '1'

  const back = <Link to="/orders" className="back-link"><Icon name="arrowLeft" size={16} /> All orders</Link>

  if (!user) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="lock" title="Sign in to view this order" action={<Link to={`/login?redirect=/orders/${orderId}`} className="btn">Sign in</Link>} />
        </div>
      </div>
    )
  }

  if (error) {
    return (
      <div className="page">
        {back}
        {error.status === 404
          ? <ErrorState title="Order not found" message="This order doesn’t exist or belongs to another account." />
          : <ErrorState message={error.message} onRetry={reload} />}
      </div>
    )
  }

  if (!order) {
    return <div className="page">{back}<PageLoader label="Loading your order…" /></div>
  }

  async function handleCancel() {
    let updated
    const cancelled = await confirm({
      title: `Cancel order #${order.id}?`,
      message: order.paymentStatus === 'Succeeded'
        ? `Your payment of ${formatPrice(order.total)} will be refunded. This can’t be undone.`
        : 'The order will be cancelled. This can’t be undone.',
      confirmLabel: 'Cancel order',
      cancelLabel: 'Keep order',
      busyLabel: 'Cancelling…',
      tone: 'danger',
      icon: 'xCircle',
      action: async () => {
        updated = await apiRequest(`/api/orders/${order.id}/cancel`, { method: 'POST', token })
      },
    })
    if (cancelled) {
      setOrder(updated)
      toast.success(`Order #${order.id} was cancelled.`)
    }
  }

  const lastAttempt = order.payments.at(-1)
  const paymentFailed = order.canPay && lastAttempt?.paymentStatus === 'Failed'

  return (
    <div className="page">
      {back}

      <div className="page-header">
        <div>
          <span className="eyebrow">Order #{order.id}</span>
          <h1>{order.canPay ? 'Awaiting payment' : (HEADLINES[order.orderStatus] ?? 'Thank you for your order')}</h1>
          <p className="muted">Placed {formatDate(order.createdAtUtc)}</p>
        </div>
        <div className="row">
          <StatusBadge status={order.orderStatus} />
          <PaymentBadge status={order.paymentStatus} method={order.paymentMethod} />
        </div>
      </div>

      {justPlaced && order.orderStatus === 'Confirmed' && (
        <Alert tone="success">
          <strong>Your order is confirmed.</strong>{' '}
          {order.paymentMethod === 'CashOnDelivery'
            ? `Please have ${formatPrice(order.total)} ready for the courier.`
            : `We charged ${formatPrice(order.total)} to your card ending ${lastAttempt?.cardLast4}.`}
        </Alert>
      )}

      {order.canPay && (
        <section className="card stack payment-retry">
          <div className="row">
            <span className="dialog-icon is-danger"><Icon name={paymentFailed ? 'xCircle' : 'card'} size={22} /></span>
            <div>
              <h3>{paymentFailed ? 'Your payment didn’t go through' : 'Complete your payment'}</h3>
              <p className="muted">
                {paymentFailed ? `${lastAttempt.failureReason} ` : ''}
                Nothing has been charged and no items are reserved yet. Try again or use another card.
              </p>
            </div>
          </div>
          <RetryPayment order={order} onPaid={setOrder} />
        </section>
      )}

      <div className="split-layout">
        <div className="stack">
          <section className="card stack">
            <h3>Delivery progress</h3>
            <DeliveryTracker order={order} />
          </section>

          <section className="card stack">
            <h3>Items</h3>
            <OrderItems items={order.items} />
            <hr className="divider" />
            <OrderTotals totals={order} />
          </section>
        </div>

        <aside className="sticky-aside">
          <section className="card stack">
            <h3>Delivery address</h3>
            <AddressBlock order={order} />
          </section>

          <section className="card stack">
            <div className="row-between">
              <h3>Payment</h3>
              <span className="muted">{PAYMENT_METHOD_LABELS[order.paymentMethod]}</span>
            </div>
            <PaymentAttempts payments={order.payments} />
          </section>

          {order.canCancel && (
            <button type="button" className="btn btn-danger-ghost" onClick={handleCancel}>
              <Icon name="xCircle" size={16} /> Cancel order
            </button>
          )}
        </aside>
      </div>
    </div>
  )
}

export default OrderDetailsPage
