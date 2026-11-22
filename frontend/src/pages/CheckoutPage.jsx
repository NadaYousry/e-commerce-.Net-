import { useState } from 'react'
import { apiRequest, formatPrice } from '../api'
import { emptyCard, toCardPayload, withCardFieldErrors } from '../cardPayment'
import CardFields from '../components/CardFields'
import FormField from '../components/FormField'
import { OrderTotals } from '../components/OrderParts'
import { Alert, EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import ProductImage from '../components/ui/ProductImage'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'
import { useForm } from '../useForm'
import { validateCheckout } from '../validation'

const initialValues = {
  fullName: '',
  phoneNumber: '',
  // No default: the delivery fee is only shown once the customer picks a country.
  countryCode: '',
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
  const { cart, token, user, refreshCart } = useStore()
  const { navigate } = useRouter()
  const form = useForm({ ...initialValues, fullName: user.displayName }, validateCheckout)
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = form
  const [status, setStatus] = useState('')
  const [submitting, setSubmitting] = useState(false)
  // One id per visit to the checkout page. If the same order is submitted twice (double click, retry after a
  // network error), the server sees the same id and returns the existing order instead of creating another.
  const [checkoutId] = useState(() => crypto.randomUUID())

  const countriesQuery = useApiQuery('/api/delivery/countries')
  const countries = countriesQuery.data
  // Whenever the country changes, the server re-prices the cart with that country's delivery fee.
  // The page never adds the fee itself: it shows the totals exactly as the server calculated them.
  const summaryQuery = useApiQuery(
    values.countryCode ? `/api/checkout/summary?country=${encodeURIComponent(values.countryCode)}` : null,
    { token },
  )
  const summary = summaryQuery.data
  const deliveryError = summaryQuery.error && (summaryQuery.error.fieldErrors?.countryCode ?? summaryQuery.error.message)

  async function handleCheckout(event) {
    event.preventDefault()
    setStatus('')

    if (!validateAll(event.currentTarget)) {
      return
    }

    setSubmitting(true)

    try {
      // No items or prices are sent: the server orders what's in the cart it stores, prices it,
      // adds delivery and charges the total it calculates.
      const order = await apiRequest('/api/checkout', {
        method: 'POST',
        token,
        body: {
          address: {
            fullName: values.fullName,
            phoneNumber: values.phoneNumber,
            countryCode: values.countryCode,
            city: values.city,
            streetAddress: values.streetAddress,
            buildingApartmentDetails: values.buildingApartmentDetails.trim() || null,
          },
          paymentMethod: values.paymentMethod,
          card: values.paymentMethod === 'MockCard' ? toCardPayload(values) : null,
          checkoutId,
        },
      })

      // The order exists even if the card was declined: the server emptied the cart into the order.
      // The result page shows success, or the failure reason with a form to try again.
      await refreshCart()
      navigate(`/orders/${order.id}/payment`, { replace: true })
    } catch (error) {
      setStatus(applyServerError(withCardFieldErrors(error)))
      if (error.status === 409 || error.status === 400) {
        refreshCart()
      }
      setSubmitting(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })
  // No order without a delivery fee from the server for the chosen country.
  const canSubmit = cart.lines.length > 0 && !cart.hasIssues && Boolean(summary) && !summary.hasIssues
  const deliveryNote = !values.countryCode ? 'Choose a country' : summaryQuery.loading ? 'Calculating…' : 'Unavailable'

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
            <FormField
              as="select"
              label="Country"
              required
              autoComplete="country"
              disabled={!countries}
              {...fieldProps('countryCode')}
              error={errors.countryCode ?? deliveryError}
              hint={summary?.delivery.deliveryEstimate ? `Delivery in ${summary.delivery.deliveryEstimate}` : undefined}
            >
              <option value="">{countries ? 'Choose a country' : 'Loading countries…'}</option>
              {countries?.map((country) => (
                <option key={country.countryCode} value={country.countryCode}>{country.name}</option>
              ))}
            </FormField>
            <FormField label="City" required autoComplete="address-level2" maxLength={100} {...fieldProps('city')} />
          </div>
          {countriesQuery.error && (
            <Alert tone="error">
              Couldn’t load delivery countries. <button type="button" className="link" onClick={countriesQuery.reload}>Try again</button>
            </Alert>
          )}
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
            : !summary
              ? 'Choose a delivery country to continue'
              : <><Icon name="lock" size={17} /> {values.paymentMethod === 'MockCard' ? `Pay ${formatPrice(summary.total)}` : `Place order · ${formatPrice(summary.total)}`}</>}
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
            {cart.lines.map((line) => (
              <div key={line.productId} className="mini-line">
                <ProductImage src={line.imageUrl} iconSize={18} />
                <div>
                  <strong>{line.productName}</strong>
                  <span className="muted">Qty {line.quantity}</span>
                  {line.issue && <span className="line-issue"><Icon name="alert" size={14} /> {line.issueMessage}</span>}
                </div>
                <span>{line.issue ? '—' : formatPrice(line.lineTotal)}</span>
              </div>
            ))}
          </div>

          <hr className="divider" />
          {summary
            ? <OrderTotals totals={summary} />
            : <OrderTotals totals={cart} totalLabel="Total before delivery" deliveryNote={deliveryNote} />}

          {summary && summary.deliveryFee > 0 && summary.delivery.amountUntilFreeDelivery > 0 && (
            <Alert>Add {formatPrice(summary.delivery.amountUntilFreeDelivery)} more to get free delivery to {summary.delivery.countryName}.</Alert>
          )}
          {cart.hasIssues && (
            <Alert tone="warning">Some items can’t be ordered right now. <Link to="/cart" className="link">Review your cart</Link></Alert>
          )}
        </div>
      </aside>
    </div>
  )
}

function CheckoutPage() {
  const { cart, cartError, refreshCart, user, isCustomer } = useStore()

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

  if (!cart) {
    return (
      <div className="page">
        {cartError
          ? <ErrorState title="Couldn’t load your cart" message={cartError} onRetry={refreshCart} />
          : <div className="card stack-sm"><Skeleton /><Skeleton /><Skeleton height={22} /></div>}
      </div>
    )
  }

  if (cart.lines.length === 0) {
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
          <p className="muted">Secure checkout. Choose your country to see the delivery fee and estimate.</p>
        </div>
        <Link to="/cart" className="back-link"><Icon name="arrowLeft" size={16} /> Back to cart</Link>
      </div>
      <CheckoutForm />
    </div>
  )
}

export default CheckoutPage
