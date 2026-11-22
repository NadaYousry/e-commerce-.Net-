import { TEST_CARDS } from '../cardPayment'
import FormField from './FormField'

function formatCardNumber(value) {
  return value.replace(/\D/g, '').slice(0, 19).replace(/(\d{4})(?=\d)/g, '$1 ')
}

function formatExpiry(value) {
  const digits = value.replace(/\D/g, '').slice(0, 4)
  return digits.length > 2 ? `${digits.slice(0, 2)}/${digits.slice(2)}` : digits
}

/** Card inputs wired into a useForm instance (values, errors, handleChange, handleBlur). */
function CardFields({ form, onUseTestCard }) {
  const { values, errors, handleChange, handleBlur } = form

  function change(name, format) {
    return (event) => handleChange({ target: { name, value: format(event.target.value), type: 'text' } })
  }

  return (
    <div className="form-grid">
      <FormField
        label="Card number"
        name="cardNumber"
        required
        inputMode="numeric"
        autoComplete="cc-number"
        placeholder="1234 5678 9012 3456"
        value={values.cardNumber}
        error={errors.cardNumber}
        onChange={change('cardNumber', formatCardNumber)}
        onBlur={handleBlur}
      />
      <FormField label="Name on card" name="cardName" required autoComplete="cc-name" maxLength={100}
        value={values.cardName} error={errors.cardName} onChange={handleChange} onBlur={handleBlur} />
      <div className="form-row">
        <FormField label="Expiry (MM/YY)" name="cardExpiry" required inputMode="numeric" autoComplete="cc-exp" placeholder="08/29"
          value={values.cardExpiry} error={errors.cardExpiry} onChange={change('cardExpiry', formatExpiry)} onBlur={handleBlur} />
        <FormField label="Security code" name="cardCvc" required inputMode="numeric" autoComplete="cc-csc" placeholder="123" maxLength={4}
          value={values.cardCvc} error={errors.cardCvc} onChange={change('cardCvc', (v) => v.replace(/\D/g, '').slice(0, 4))} onBlur={handleBlur} />
      </div>
      <div className="test-cards">
        <span className="eyebrow">Test cards (no real money moves)</span>
        <ul>
          {TEST_CARDS.map((card) => (
            <li key={card.number}>
              <button type="button" className="link" onClick={() => onUseTestCard(card.number)}>{card.number}</button>
              <span className="subtle">{card.result}</span>
            </li>
          ))}
        </ul>
        <small className="subtle">Use any future expiry date and any 3-digit code.</small>
      </div>
    </div>
  )
}

export default CardFields
