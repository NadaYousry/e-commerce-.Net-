import { formatDate, formatPrice } from '../api'
import {
  DELIVERY_PATH,
  PAYMENT_METHOD_LABELS,
  PAYMENT_TONES,
  STATUS_LABELS,
  STATUS_TONES,
  STEP_HINTS,
  STEP_LABELS,
  paymentLabel,
} from '../orderStatus'
import { Link } from '../router'
import Icon from './ui/Icon'
import ProductImage from './ui/ProductImage'

export function StatusBadge({ status }) {
  return <span className={`badge badge-${STATUS_TONES[status] ?? 'info'}`}>{STATUS_LABELS[status] ?? status}</span>
}

export function PaymentBadge({ status, method }) {
  const tone = PAYMENT_TONES[status]
  return <span className={tone ? `badge badge-${tone}` : 'badge'}>{paymentLabel(status, method)}</span>
}

/**
 * Subtotal, discounts, delivery and total - always the numbers the server calculated.
 * The cart has no delivery fee (it depends on the country chosen at checkout), so the delivery row is only
 * shown when the totals include one, or with `deliveryNote` (e.g. "Choose a country") while it's unknown.
 */
export function OrderTotals({ totals, totalLabel = 'Total', deliveryNote, children }) {
  const hasDelivery = typeof totals.deliveryFee === 'number'
  return (
    <div className="summary">
      <div className="summary-row"><span>Subtotal</span><span>{formatPrice(totals.subtotal)}</span></div>
      {totals.discountTotal > 0 && (
        <div className="summary-row is-discount"><span>Discounts</span><span>−{formatPrice(totals.discountTotal)}</span></div>
      )}
      {hasDelivery ? (
        <div className="summary-row">
          <span>Delivery</span>
          <span>{totals.deliveryFee === 0 ? 'Free' : formatPrice(totals.deliveryFee)}</span>
        </div>
      ) : deliveryNote && (
        <div className="summary-row is-muted"><span>Delivery</span><span>{deliveryNote}</span></div>
      )}
      {children}
      <div className="summary-row is-total"><span>{totalLabel}</span><span>{formatPrice(totals.total)}</span></div>
    </div>
  )
}

/**
 * The delivery timeline: completed steps (with dates), the current step highlighted, upcoming steps muted.
 * A cancelled order shows the steps it reached, then the cancellation.
 */
export function DeliveryTracker({ order }) {
  const reachedAt = {}
  for (const entry of order.statusHistory) {
    reachedAt[entry.status] ??= entry.changedAtUtc
  }

  const cancelled = order.orderStatus === 'Cancelled'
  const currentIndex = cancelled
    ? Math.max(-1, ...DELIVERY_PATH.map((step, index) => (reachedAt[step] ? index : -1)))
    : DELIVERY_PATH.indexOf(order.orderStatus)

  const steps = DELIVERY_PATH.map((step, index) => ({
    key: step,
    label: STEP_LABELS[step],
    hint: STEP_HINTS[step],
    state: index < currentIndex || (cancelled && index === currentIndex) ? 'done' : index === currentIndex ? 'current' : 'upcoming',
    date: reachedAt[step],
  }))

  if (cancelled) {
    // Steps after the cancellation never happen; show the cancellation as the final, current step.
    steps.splice(currentIndex + 1, steps.length, {
      key: 'Cancelled',
      label: 'Cancelled',
      hint: 'This order was cancelled. Any payment was refunded and stock returned.',
      state: 'cancelled',
      date: reachedAt.Cancelled,
    })
  }

  return (
    <ol className="tracker" aria-label="Delivery progress">
      {steps.map((step) => (
        <li key={step.key} className={`tracker-step is-${step.state}`} aria-current={step.state === 'current' ? 'step' : undefined}>
          <span className="tracker-dot" aria-hidden="true">
            {step.state === 'done' && <Icon name="check" size={14} strokeWidth={2.5} />}
            {step.state === 'cancelled' && <Icon name="x" size={14} strokeWidth={2.5} />}
          </span>
          <div className="tracker-body">
            <strong>
              {step.label}
              <span className="sr-only">
                {step.state === 'done' ? ' (completed)' : step.state === 'current' ? ' (current step)' : step.state === 'upcoming' ? ' (upcoming)' : ''}
              </span>
            </strong>
            {step.date ? <span className="subtle">{formatDate(step.date)}</span> : null}
            {(step.state === 'current' || step.state === 'cancelled') && <span className="muted">{step.hint}</span>}
          </div>
        </li>
      ))}
    </ol>
  )
}

export function OrderItems({ items, linkProducts = true }) {
  return (
    <div className="mini-lines">
      {items.map((item) => (
        <div key={item.productId} className="mini-line">
          <ProductImage src={item.imageUrl} iconSize={18} />
          <div>
            {linkProducts ? <Link to={`/products/${item.productId}`}><strong>{item.productName}</strong></Link> : <strong>{item.productName}</strong>}
            <span className="muted">
              {item.quantity} × {formatPrice(item.unitPrice)}
              {item.originalUnitPrice > item.unitPrice && <> <s className="subtle">{formatPrice(item.originalUnitPrice)}</s></>}
            </span>
          </div>
          <strong>{formatPrice(item.lineTotal)}</strong>
        </div>
      ))}
    </div>
  )
}

export function AddressBlock({ order }) {
  return (
    <div className="stack-sm">
      <strong>{order.fullName}</strong>
      <span className="muted">{order.phoneNumber}</span>
      <span className="muted">
        {order.streetAddress}{order.buildingApartmentDetails && `, ${order.buildingApartmentDetails}`}
      </span>
      <span className="muted">{order.city}, {order.country}</span>
    </div>
  )
}

export function PaymentAttempts({ payments }) {
  if (payments.length === 0) {
    return <p className="muted">No payment attempts yet.</p>
  }

  return (
    <ul className="attempts">
      {payments.map((payment) => (
        <li key={payment.id}>
          <Icon name={payment.paymentMethod === 'MockCard' ? 'card' : 'cash'} size={18} />
          <div>
            <strong>
              {PAYMENT_METHOD_LABELS[payment.paymentMethod]}{payment.cardLast4 && ` •••• ${payment.cardLast4}`}
            </strong>
            <span className="subtle">{formatDate(payment.createdAtUtc)} · {formatPrice(payment.amount)}</span>
            {payment.failureReason && <span className="line-issue"><Icon name="alert" size={14} /> {payment.failureReason}</span>}
          </div>
          <PaymentBadge status={payment.paymentStatus} method={payment.paymentMethod} />
        </li>
      ))}
    </ul>
  )
}
