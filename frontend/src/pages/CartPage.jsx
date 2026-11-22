import { useState } from 'react'
import { formatPrice } from '../api'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { Alert, EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import Price from '../components/ui/Price'
import ProductImage from '../components/ui/ProductImage'
import { useToast } from '../components/ui/Toast'
import { OrderTotals } from '../components/OrderParts'
import { Link } from '../router'
import { useStore } from '../store'

function CartSkeleton() {
  return (
    <div className="page">
      <div className="split-layout">
        <div className="card stack"><Skeleton height={72} /><Skeleton height={72} /></div>
        <div className="card stack-sm"><Skeleton /><Skeleton /><Skeleton height={22} /></div>
      </div>
    </div>
  )
}

function CartPage() {
  const { cart, cartError, itemCount, setQuantity, removeFromCart, refreshCart } = useStore()
  const confirm = useConfirm()
  const toast = useToast()
  // The product whose line is being updated, so its buttons can't be clicked again mid-request.
  const [busyId, setBusyId] = useState(null)

  if (!cart) {
    return cartError
      ? <div className="page"><ErrorState title="Couldn’t load your cart" message={cartError} onRetry={refreshCart} /></div>
      : <CartSkeleton />
  }

  if (cart.lines.length === 0) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="bag" title="Your cart is empty" action={<Link to="/" className="btn">Start shopping</Link>}>
            Browse the collection and add something you love. Your cart is saved for you, even after you sign out.
          </EmptyState>
        </div>
      </div>
    )
  }

  async function update(productId, action) {
    setBusyId(productId)
    try {
      const updated = await action()
      updated?.notices?.forEach((notice) => toast.info(notice))
    } catch (error) {
      toast.error(error.message)
      refreshCart()
    } finally {
      setBusyId(null)
    }
  }

  async function handleRemove(line) {
    const removed = await confirm({
      title: 'Remove item?',
      message: `Remove “${line.productName}” from your cart?`,
      confirmLabel: 'Remove',
      tone: 'danger',
      icon: 'trash',
    })
    if (removed) {
      await update(line.productId, () => removeFromCart(line.productId))
      toast.success(`${line.productName} removed from your cart.`)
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
            {cart.lines.map((line) => {
              const { issue } = line
              const busy = busyId === line.productId
              return (
                <div key={line.productId} className={issue ? 'cart-line has-issue' : 'cart-line'}>
                  <Link to={`/products/${line.productId}`} className="cart-line-media" tabIndex={-1} aria-hidden="true">
                    <ProductImage src={line.imageUrl} iconSize={22} />
                  </Link>
                  <div className="cart-line-info">
                    <Link to={`/products/${line.productId}`}><strong>{line.productName}</strong></Link>
                    {issue !== 'Unavailable' && <Price price={line.unitPrice} finalPrice={line.finalUnitPrice} />}
                    {issue && <span className="line-issue"><Icon name="alert" size={15} /> {line.issueMessage}</span>}
                    <div className="cart-line-controls">
                      {issue !== 'Unavailable' && (
                        <div className="qty-stepper" role="group" aria-label={`Quantity of ${line.productName}`}>
                          <button type="button" onClick={() => update(line.productId, () => setQuantity(line.productId, line.quantity - 1))}
                            disabled={busy || line.quantity <= 1} aria-label="Decrease quantity">
                            <Icon name="minus" size={15} />
                          </button>
                          <output>{line.quantity}</output>
                          <button type="button" onClick={() => update(line.productId, () => setQuantity(line.productId, line.quantity + 1))}
                            disabled={busy || line.quantity >= line.availableStock} aria-label="Increase quantity">
                            <Icon name="plus" size={15} />
                          </button>
                        </div>
                      )}
                      {issue === 'InsufficientStock' && (
                        <button type="button" className="link" disabled={busy}
                          onClick={() => update(line.productId, () => setQuantity(line.productId, line.availableStock))}>
                          Set to {line.availableStock}
                        </button>
                      )}
                      <button type="button" className="btn btn-danger-ghost btn-sm" disabled={busy} onClick={() => handleRemove(line)}>
                        <Icon name="trash" size={15} /> Remove
                      </button>
                    </div>
                  </div>
                  <span className="cart-line-total">{issue ? '—' : formatPrice(line.lineTotal)}</span>
                </div>
              )
            })}
          </div>
        </section>

        <aside className="sticky-aside">
          <div className="card stack">
            <h3>Order summary</h3>
            <OrderTotals totals={cart} />
            {cart.hasIssues && (
              <Alert tone="warning">Some items can’t be ordered as they are. Update or remove them to continue.</Alert>
            )}
            {cart.hasIssues ? (
              <button type="button" className="btn btn-lg btn-block" disabled>Proceed to checkout</button>
            ) : (
              <Link to="/checkout" className="btn btn-lg btn-block">Proceed to checkout <Icon name="arrowRight" size={18} /></Link>
            )}
            {cart.deliveryFee > 0 && cart.amountUntilFreeDelivery > 0 && !cart.hasIssues && (
              <Alert>Add {formatPrice(cart.amountUntilFreeDelivery)} more to get free delivery.</Alert>
            )}
            <p className="subtle" style={{ fontSize: '0.82rem' }}>Prices and totals are calculated by our server and confirmed when you place your order.</p>
          </div>
        </aside>
      </div>
    </div>
  )
}

export default CartPage
