import { useState } from 'react'
import { apiRequest, formatPrice } from '../api'
import { emptyCard, toCardPayload, withCardFieldErrors } from '../cardPayment'
import CardFields from '../components/CardFields'
import FormField from '../components/FormField'
import { OrderTotals } from '../components/OrderParts'
import { Alert, EmptyState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import ProductImage from '../components/ui/ProductImage'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useCartQuote } from '../useCartQuote'
import { useForm } from '../useForm'
import { validateCheckout } from '../validation'

const initialValues = {
  fullName: '',
  phoneNumber: '',
  country: 'Egypt',
  city: '',
  streetAddress: '',
  buildingApartmentDetails: '',
  paymentMethod: 'MockCard',
  ...emptyCard,
}

const PAYMENT_OPTIONS = [
  { value: 'MockCard', icon: 'card', title: 'Card', text: 'Pay now with a debit or credit card.' },
  { value: 'CashOnDelivery', icon: 'cash', title: 'Cash on delivery', text: 'Pay the courier when your order arrives.' },
]

function CheckoutForm() {
  const { cart, token, user, clearCart } = useStore()
  const { navigate } = useRouter()
  const { quote, loading: quoteLoading, error: quoteError, reload } = useCartQuote()
  const form = useForm({ ...initialValues, fullName: user.displayName }, validateCheckout)
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = form
  const [status, setStatus] = useState('')
  const [submitting, setSubmitting] = useState(false)

  async function handleCheckout(event) {
    event.preventDefault()
    setStatus('')

    if (!validateAll(event.currentTarget)) {
      return
    }

    setSubmitting(true)

    try {
      // Only WHAT is being bought is sent; the server prices it, adds delivery and charges the total it calculates.
      const order = await apiRequest('/api/checkout', {
        method: 'POST',
        token,
        body: {
          items: cart.map((item) => ({ productId: item.productId, quantity: item.quantity })),
          address: {
            fullName: values.fullName,
            phoneNumber: values.phoneNumber,
            country: values.country,
            city: values.city,
            streetAddress: values.streetAddress,
            buildingApartmentDetails: values.buildingApartmentDetails.trim() || null,
          },
          paymentMethod: values.paymentMethod,
          card: values.paymentMethod === 'MockCard' ? toCardPayload(values) : null,
        },
      })

      // The order exists even if the card was declined: the cart is now the order, which can be paid again.
      clearCart()
      navigate(`/orders/${order.id}?placed=1`, { replace: true })
    } catch (error) {
      setStatus(applyServerError(withCardFieldErrors(error)))
      if (error.status === 409) {
        reload()
      }
      setSubmitting(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })
  const canSubmit = quote && !quote.hasIssues && !quoteLoading

  return (
    <div className="split-layout">
      <form className="stack" onSubmit={handleCheckout} noValidate>
        <section className="card form-grid">
          <h3 className="section-title"><span className="step-number">1</span> Delivery address</h3>
          <div className="form-row">
            <FormField label="Full name" required autoComplete="name" maxLength={100} {...fieldProps('fullName')} />
            <FormField label="Phone number" type="tel" required autoComplete="tel" placeholder="+20 100 000 0000" {...fieldProps('phoneNumber')} />
          </div>
          <FormField label="Street address" required autoComplete="address-line1" maxLength={200} {...fieldProps('streetAddress')} />
          <FormField label="Building / apartment" autoComplete="address-line2" maxLength={100} {...fieldProps('buildingApartmentDetails')} />
          <div className="form-row">
            <FormField label="City" required autoComplete="address-level2" maxLength={100} {...fieldProps('city')} />
            <FormField label="Country" required autoComplete="country-name" maxLength={100} {...fieldProps('country')} />
          </div>
        </section>

        <section className="card form-grid">
          <h3 className="section-title"><span className="step-number">2</span> Payment</h3>
          <div className="option-cards" role="radiogroup" aria-label="Payment method">
            {PAYMENT_OPTIONS.map((option) => (
              <label key={option.value} className="option-card">
                <input
                  type="radio"
                  name="paymentMethod"
                  value={option.value}
                  checked={values.paymentMethod === option.value}
                  onChange={handleChange}
                />
                <Icon name={option.icon} size={22} />
                <span>
                  <strong>{option.title}</strong>
                  <small>{option.text}</small>
                </span>
              </label>
            ))}
          </div>

          {values.paymentMethod === 'MockCard' && (
            <CardFields
              form={form}
              onUseTestCard={(number) => handleChange({ target: { name: 'cardNumber', value: number, type: 'text' } })}
            />
          )}
        </section>

        {status && <Alert tone="error">{status}</Alert>}

        <button type="submit" className="btn btn-lg btn-block" disabled={submitting || !canSubmit}>
          {submitting && <span className="spinner" aria-hidden="true" />}
          {submitting
            ? 'Placing your order…'
            : quote
              ? <><Icon name="lock" size={17} /> {values.paymentMethod === 'MockCard' ? `Pay ${formatPrice(quote.total)}` : `Place order · ${formatPrice(quote.total)}`}</>
              : 'Place order'}
        </button>
        <p className="subtle" style={{ fontSize: '0.82rem', textAlign: 'center' }}>
          The total is calculated and confirmed by our server when you place the order.
        </p>
      </form>

      <aside className="sticky-aside">
        <div className="card stack">
          <div className="row-between">
            <h3>Order summary</h3>
            <Link to="/cart" className="link">Edit cart</Link>
          </div>

          <div className="mini-lines">
            {cart.map((item) => {
              const line = quote?.lines.find((candidate) => candidate.productId === item.productId)
              return (
                <div key={item.productId} className="mini-line">
                  <ProductImage src={item.imageUrl} iconSize={18} />
                  <div>
                    <strong>{item.productName}</strong>
                    <span className="muted">Qty {item.quantity}</span>
                    {line?.issue && <span className="line-issue"><Icon name="alert" size={14} /> {line.issueMessage}</span>}
                  </div>
                  <span>{line ? (line.issue ? '—' : formatPrice(line.lineTotal)) : <Skeleton width={60} />}</span>
                </div>
              )
            })}
          </div>

          <hr className="divider" />
          {quoteError ? (
            <Alert tone="error">Couldn’t calculate your total. <button type="button" className="link" onClick={reload}>Try again</button></Alert>
          ) : quote ? (
            <OrderTotals totals={quote} />
          ) : (
            <div className="stack-sm"><Skeleton /><Skeleton /><Skeleton height={22} /></div>
          )}

          {quote?.deliveryFee > 0 && quote.amountUntilFreeDelivery > 0 && (
            <Alert>Add {formatPrice(quote.amountUntilFreeDelivery)} more to get free delivery.</Alert>
          )}
          {quote?.hasIssues && (
            <Alert tone="warning">Some items can’t be ordered right now. <Link to="/cart" className="link">Review your cart</Link></Alert>
          )}
        </div>
      </aside>
    </div>
  )
}

function CheckoutPage() {
  const { cart, user, isCustomer } = useStore()

  if (!user) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="lock" title="Sign in to check out" action={<Link to="/login?redirect=/checkout" className="btn">Sign in</Link>}>
            Your cart is saved. Sign in or create an account to place your order.
          </EmptyState>
        </div>
      </div>
    )
  }

  if (!isCustomer) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="ban" title="Checkout isn’t available for this account">Only customer accounts can place orders.</EmptyState>
        </div>
      </div>
    )
  }

  if (cart.length === 0) {
    return (
      <div className="page">
        <div className="card">
          <EmptyState icon="bag" title="Your cart is empty" action={<Link to="/" className="btn">Browse products</Link>}>
            Add something to your cart to check out.
          </EmptyState>
        </div>
      </div>
    )
  }

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Checkout</h1>
          <p className="muted">Secure checkout. Delivery across Egypt in 2–5 days.</p>
        </div>
        <Link to="/cart" className="back-link"><Icon name="arrowLeft" size={16} /> Back to cart</Link>
      </div>
      <CheckoutForm />
    </div>
  )
}

export default CheckoutPage
