// Helpers for the card form (kept out of CardFields.jsx so that file only exports a component).

// The mock gateway's test cards (like a real provider's sandbox).
export const TEST_CARDS = [
  { number: '4242 4242 4242 4242', result: 'Payment succeeds' },
  { number: '4000 0000 0000 0002', result: 'Card declined' },
  { number: '4000 0000 0000 9995', result: 'Insufficient funds' },
]

export const emptyCard = { cardNumber: '', cardName: '', cardExpiry: '', cardCvc: '' }

// "MM/YY" -> { expiryMonth, expiryYear }. The API re-validates everything, including the Luhn check.
export function toCardPayload(values) {
  const [month, year] = values.cardExpiry.split('/')
  return {
    number: values.cardNumber,
    holderName: values.cardName,
    expiryMonth: Number(month),
    expiryYear: 2000 + Number(year),
    cvc: values.cardCvc,
  }
}

// The API reports card problems as Card.Number, Card.ExpiryMonth...; map them onto this form's fields.
const SERVER_FIELD_MAP = { number: 'cardNumber', holderName: 'cardName', expiryMonth: 'cardExpiry', expiryYear: 'cardExpiry', cvc: 'cardCvc' }

export function withCardFieldErrors(error) {
  const fieldErrors = {}
  for (const [name, message] of Object.entries(error.fieldErrors ?? {})) {
    fieldErrors[SERVER_FIELD_MAP[name] ?? name] = message
  }
  return { ...error, message: error.message, fieldErrors }
}

