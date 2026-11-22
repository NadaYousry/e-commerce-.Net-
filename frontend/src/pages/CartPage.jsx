import { formatPrice } from '../api'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { Alert, EmptyState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import Price from '../components/ui/Price'
import ProductImage from '../components/ui/ProductImage'
import { useToast } from '../components/ui/Toast'
import { Link } from '../router'
import { useStore } from '../store'
import { useCartQuote } from '../useCartQuote'

export function OrderSummary({ quote, loading, children }) {
  if (!quote) {
    return (
      <div className="summary" aria-busy="true">
        <Skeleton height={14} />
        <Skeleton height={14} />
        <Skeleton height={22} />
      </div>
    )
  }

  return (
    <div className="summary" aria-busy={loading}>
      <div className="summary-row"><span>Subtotal</span><span>{formatPrice(quote.subtotal)}</span></div>
      {quote.discountTotal > 0 && (
        <div className="summary-row is-discount"><span>Discounts</span><span>−{formatPrice(quote.discountTotal)}</span></div>
      )}
      {quote.deliveryFee !== undefined && (
        <div className="summary-row">
          <span>Delivery</span>
          <span>{quote.deliveryFee === 0 ? 'Free' : formatPrice(quote.deliveryFee)}</span>
        </div>
      )}
      {children}
      <div className="summary-row is-total"><span>Total</span><span>{formatPrice(quote.total)}</span></div>
    </div>
  )
}

function CartPage() {
  const { cart, itemCount, changeQuantity, removeFromCart } = useStore()
  const { quote, loading, error, reload } = useCartQuote()
  const confirm = useConfirm()
  const toast = useToast()

  if (cart.length === 0) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="bag" title="Your cart is empty" action={<Link to="/" className="btn">Start shopping</Link>}>
            Browse the collection and add something you love. Your cart is saved on this device.
          </EmptyState>
        </div>
      </div>
    )
  }

  const linesById = new Map((quote?.lines ?? []).map((line) => [line.productId, line]))

  async function handleRemove(item) {
    const removed = await confirm({
      title: 'Remove item?',
      message: `Remove “${item.productName}” from your cart?`,
      confirmLabel: 'Remove',
      tone: 'danger',
      icon: 'trash',
    })
    if (removed) {
      removeFromCart(item.productId)
      toast.success(`${item.productName} removed from your cart.`)
    }
  }

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Your cart</h1>
          <p className="muted">{itemCount} {itemCount === 1 ? 'item' : 'items'}</p>
        </div>
        <Link to="/" className="back-link"><Icon name="arrowLeft" size={16} /> Continue shopping</Link>
      </div>

      <div className="split-layout">
        <section className="card" aria-label="Cart items">
          <div className="cart-lines">
            {cart.map((item) => {
              const line = linesById.get(item.productId)
              const issue = line?.issue
              const max = item.maxQuantity ?? Infinity
              return (
                <div key={item.productId} className={issue ? 'cart-line has-issue' : 'cart-line'}>
                  <Link to={`/products/${item.productId}`} className="cart-line-media" tabIndex={-1} aria-hidden="true">
                    <ProductImage src={item.imageUrl} iconSize={22} />
                  </Link>
                  <div className="cart-line-info">
                    <Link to={`/products/${item.productId}`}><strong>{item.productName}</strong></Link>
                    <Price price={line?.unitPrice ?? item.originalPrice ?? item.price} finalPrice={line?.finalUnitPrice ?? item.price} />
                    {issue && <span className="line-issue"><Icon name="alert" size={15} /> {line.issueMessage}</span>}
                    <div className="cart-line-controls">
                      <div className="qty-stepper" role="group" aria-label={`Quantity of ${item.productName}`}>
                        <button type="button" onClick={() => changeQuantity(item.productId, -1)} disabled={item.quantity <= 1} aria-label="Decrease quantity">
                          <Icon name="minus" size={15} />
                        </button>
                        <output>{item.quantity}</output>
                        <button type="button" onClick={() => changeQuantity(item.productId, 1)} disabled={item.quantity >= max || issue === 'Unavailable'} aria-label="Increase quantity">
                          <Icon name="plus" size={15} />
                        </button>
                      </div>
                      {issue === 'InsufficientStock' && (
                        <button type="button" className="link" onClick={() => changeQuantity(item.productId, line.availableStock - item.quantity)}>
                          Set to {line.availableStock}
                        </button>
                      )}
                      <button type="button" className="btn btn-danger-ghost btn-sm" onClick={() => handleRemove(item)}>
                        <Icon name="trash" size={15} /> Remove
                      </button>
                    </div>
                  </div>
                  <span className="cart-line-total">{line ? (issue ? '—' : formatPrice(line.lineTotal)) : formatPrice(item.price * item.quantity)}</span>
                </div>
              )
            })}
          </div>
        </section>

        <aside className="sticky-aside">
          <div className="card stack">
            <h3>Order summary</h3>
            {error ? (
              <Alert tone="error">
                Couldn’t refresh prices. <button type="button" className="link" onClick={reload}>Try again</button>
              </Alert>
            ) : (
              <OrderSummary quote={quote} loading={loading} />
            )}
            {quote?.hasIssues && (
              <Alert tone="warning">Some items can’t be ordered as they are. Update or remove them to continue.</Alert>
            )}
            {quote?.hasIssues || !quote ? (
              <button type="button" className="btn btn-lg btn-block" disabled>Proceed to checkout</button>
            ) : (
              <Link to="/checkout" className="btn btn-lg btn-block">Proceed to checkout <Icon name="arrowRight" size={18} /></Link>
            )}
            <p className="subtle" style={{ fontSize: '0.82rem' }}>Delivery fees are calculated at checkout. Prices are confirmed when you place your order.</p>
          </div>
        </aside>
      </div>
    </div>
  )
}

export default CartPage
