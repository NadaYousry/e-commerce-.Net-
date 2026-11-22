import { useState } from 'react'
import { apiRequest, formatPrice } from '../api'
import { emptyCard, toCardPayload, withCardFieldErrors } from '../cardPayment'
import { useStore } from '../store'
import { useForm } from '../useForm'
import { validateCard } from '../validation'
import CardFields from './CardFields'
import { Alert } from './ui/Feedback'
import Icon from './ui/Icon'

/**
 * Card form that pays an existing, unpaid order (POST /api/orders/{id}/payments).
 * The server decides the amount and the outcome; onResult receives the updated order either way.
 */
function RetryPayment({ order, onResult }) {
  const { token } = useStore()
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
      onResult(updated)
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

export default RetryPayment
