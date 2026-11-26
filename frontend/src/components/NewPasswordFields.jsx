import { PASSWORD_RULES } from '../validation'
import FormField from './FormField'
import Icon from './ui/Icon'

/** "New password" with the live rule checklist, then "Confirm password". Field names: newPassword, confirmPassword. */
function NewPasswordFields({ fieldProps, value }) {
  return (
    <>
      <FormField label="New password" type="password" required autoComplete="new-password" {...fieldProps('newPassword')} />

      <ul className="password-rules" aria-label="Password requirements">
        {PASSWORD_RULES.map((rule) => {
          const met = rule.test(value)
          return (
            <li key={rule.label} className={met ? 'met' : ''}>
              <Icon name={met ? 'check' : 'minus'} size={14} /> {rule.label}
            </li>
          )
        })}
      </ul>

      <FormField label="Confirm new password" type="password" required autoComplete="new-password" {...fieldProps('confirmPassword')} />
    </>
  )
}

export default NewPasswordFields
