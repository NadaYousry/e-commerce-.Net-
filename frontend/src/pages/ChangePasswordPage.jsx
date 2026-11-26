import { useState } from 'react'
import { apiRequest } from '../api'
import FormField from '../components/FormField'
import NewPasswordFields from '../components/NewPasswordFields'
import { Alert } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { useToast } from '../components/ui/Toast'
import { STORE_NAME } from '../config'
import { useRouter } from '../router'
import { useStore } from '../store'
import { useForm } from '../useForm'
import { validateChangePassword } from '../validation'

/**
 * Shown instead of every page while the signed-in user still has the temporary password an admin gave them.
 * Their token can't do anything else until this succeeds (the API gives it no roles).
 */
function ChangePasswordPage() {
  const { token, user, signIn, logout } = useStore()
  const { navigate } = useRouter()
  const toast = useToast()
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(
    { currentPassword: '', newPassword: '', confirmPassword: '' },
    validateChangePassword,
  )
  const [status, setStatus] = useState('')
  const [saving, setSaving] = useState(false)

  async function handleSubmit(event) {
    event.preventDefault()
    setStatus('')
    if (!validateAll(event.currentTarget)) {
      return
    }

    setSaving(true)
    try {
      const data = await apiRequest('/api/auth/change-password', {
        method: 'POST',
        token,
        body: { currentPassword: values.currentPassword, newPassword: values.newPassword },
      })
      // The new token has the user's roles, so the page they were heading to renders now.
      signIn(data)
      toast.success('Your password was changed.')
    } catch (error) {
      setStatus(applyServerError(error))
      setSaving(false)
    }
  }

  function handleLogout() {
    logout()
    navigate('/login', { replace: true })
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })

  return (
    <div className="container">
      <div className="auth-layout">
        <form onSubmit={handleSubmit} className="card auth-card" noValidate>
          <div className="stack-sm">
            <span className="eyebrow">{STORE_NAME} team</span>
            <h1>Choose a new password</h1>
            <p className="muted">
              Welcome, {user?.displayName}. You signed in with a temporary password, so please replace it with your own before continuing.
            </p>
          </div>

          {status && <Alert tone="error">{status}</Alert>}

          <div className="form-grid">
            <FormField label="Temporary password" type="password" required autoComplete="current-password" {...fieldProps('currentPassword')} />
            <NewPasswordFields fieldProps={fieldProps} value={values.newPassword} />
          </div>

          <button type="submit" className="btn btn-lg btn-block" disabled={saving}>
            {saving && <span className="spinner" aria-hidden="true" />}
            {saving ? 'Saving…' : 'Change password and continue'}
          </button>

          <button type="button" className="btn btn-ghost btn-block" onClick={handleLogout} disabled={saving}>
            <Icon name="logout" size={15} /> Sign out
          </button>
        </form>
      </div>
    </div>
  )
}

export default ChangePasswordPage
