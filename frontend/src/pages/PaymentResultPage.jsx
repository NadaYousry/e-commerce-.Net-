import { formatDate, formatPrice } from '../api'
import { OrderItems, OrderTotals } from '../components/OrderParts'
import RetryPayment from '../components/RetryPayment'
import { EmptyState, ErrorState, PageLoader } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { Link } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

/**
 * Shown right after checkout (and after a retry). Everything on it comes from the order as the server
 * stored it, so the screen can never claim a payment succeeded when it didn't.
 */
function outcomeOf(order) {
  if (order.orderStatus === 'Cancelled') return 'cancelled'
  if (order.paymentMethod === 'CashOnDelivery') return 'cod'
  if (order.paymentStatus === 'Succeeded') return 'success'
  if (order.canPay) return 'failed'
  return 'processing' // an attempt is still being processed
}

function ResultHero({ tone, icon, title, children }) {
  return (
    <div className={`result-hero is-${tone}`}>
      <span className="result-icon" aria-hidden="true"><Icon name={icon} size={30} strokeWidth={2.2} /></span>
      <h1>{title}</h1>
      <div className="result-text">{children}</div>
    </div>
  )
}

function OrderSummaryCard({ order }) {
  return (
    <section className="card stack">
      <div className="row-between">
        <h3>Order #{order.id}</h3>
        <span className="muted">{formatDate(order.createdAtUtc)}</span>
      </div>
      <OrderItems items={order.items} />
      <hr className="divider" />
      <OrderTotals totals={order} />
    </section>
  )
}

function PaymentResultPage({ orderId }) {
  const { token, user } = useStore()
  const { data: order, error, reload, setData: setOrder } = useApiQuery(user ? `/api/orders/${orderId}` : null, { token })

  if (!user) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="lock" title="Sign in to see your order" action={<Link to={`/login?redirect=/orders/${orderId}/payment`} className="btn">Sign in</Link>} />
        </div>
      </div>
    )
  }

  if (error) {
    return <div className="page"><ErrorState title="Couldn’t load your order" message={error.message} onRetry={reload} /></div>
  }

  if (!order) {
    return <div className="page"><PageLoader label="Checking your payment…" /></div>
  }

  const outcome = outcomeOf(order)
  const lastAttempt = order.payments.at(-1)
  const viewOrder = <Link to={`/orders/${order.id}`} className="btn btn-secondary">View order details</Link>
  const keepShopping = <Link to="/" className="btn btn-ghost">Continue shopping</Link>

  return (
    <div className="page result-page">
      {outcome === 'success' && (
        <>
          <ResultHero tone="success" icon="checkCircle" title="Payment successful">
            <p>We charged <strong>{formatPrice(order.total)}</strong> to your card ending in <strong>{lastAttempt?.cardLast4}</strong>.</p>
            <p className="muted">Order #{order.id} is confirmed and your items are reserved. We’ll keep you posted as it ships.</p>
          </ResultHero>
          <div className="result-actions">{viewOrder}{keepShopping}</div>
          <OrderSummaryCard order={order} />
        </>
      )}

      {outcome === 'cod' && (
        <>
          <ResultHero tone="success" icon="checkCircle" title="Order confirmed">
            <p>Please have <strong>{formatPrice(order.total)}</strong> ready for the courier. You pay when your order arrives.</p>
            <p className="muted">Order #{order.id} is confirmed and your items are reserved.</p>
          </ResultHero>
          <div className="result-actions">{viewOrder}{keepShopping}</div>
          <OrderSummaryCard order={order} />
        </>
      )}

      {outcome === 'failed' && (
        <>
          <ResultHero tone="danger" icon="xCircle" title="Payment failed">
            {lastAttempt?.failureReason && <p className="result-reason">{lastAttempt.failureReason}</p>}
            <p className="muted">
              You haven’t been charged and no items are reserved yet. Order #{order.id} is saved, so you can try again
              with the same or another card.
            </p>
          </ResultHero>
          <div className="split-layout">
            <section className="card stack">
              <h3>Try again</h3>
              <RetryPayment order={order} onResult={setOrder} />
            </section>
            <aside className="sticky-aside stack">
              <OrderSummaryCard order={order} />
              {viewOrder}
            </aside>
          </div>
        </>
      )}

      {outcome === 'processing' && (
        <ResultHero tone="info" icon="clock" title="Confirming your payment">
          <p className="muted">This usually takes a few seconds.</p>
          <button type="button" className="btn btn-secondary" onClick={reload}>Check again</button>
        </ResultHero>
      )}

      {outcome === 'cancelled' && (
        <>
          <ResultHero tone="neutral" icon="xCircle" title="This order was cancelled">
            <p className="muted">Any payment for order #{order.id} has been refunded.</p>
          </ResultHero>
          <div className="result-actions">{viewOrder}{keepShopping}</div>
        </>
      )}
    </div>
  )
}

export default PaymentResultPage
