import { useState } from 'react'
import { apiRequest } from '../api'
import NewPasswordFields from '../components/NewPasswordFields'
import { Alert } from '../components/ui/Feedback'
import { useToast } from '../components/ui/Toast'
import { STORE_NAME } from '../config'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useForm } from '../useForm'
import { validateSetPassword } from '../validation'

/**
 * Opened from the staff invitation email: /set-password?user=<id>&token=<token>.
 * The new staff member chooses their own password and is signed straight into the dashboard.
 */
function SetPasswordPage() {
  const { search, navigate } = useRouter()
  const { signIn } = useStore()
  const toast = useToast()
  const params = new URLSearchParams(search)
  const userId = params.get('user')
  const token = params.get('token')
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(
    { newPassword: '', confirmPassword: '' },
    validateSetPassword,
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
      const data = await apiRequest('/api/auth/accept-invitation', {
        method: 'POST',
        body: { userId, token, newPassword: values.newPassword },
      })
      signIn(data)
      toast.success('Your password is set. Welcome aboard!')
      navigate('/admin', { replace: true })
    } catch (error) {
      setStatus(applyServerError(error))
      setSaving(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })
  const linkIsComplete = Boolean(userId && token)

  return (
    <div className="container">
      <div className="auth-layout">
        <form onSubmit={handleSubmit} className="card auth-card" noValidate>
          <div className="stack-sm">
            <span className="eyebrow">{STORE_NAME} team</span>
            <h1>Set your password</h1>
            <p className="muted">Choose the password you’ll use to sign in to the dashboard.</p>
          </div>

          {!linkIsComplete ? (
            <Alert tone="error">This link is incomplete. Open it again from your invitation email, or ask an admin to resend it.</Alert>
          ) : (
            <>
              {status && <Alert tone="error">{status}</Alert>}
              <div className="form-grid">
                <NewPasswordFields fieldProps={fieldProps} value={values.newPassword} />
              </div>
              <button type="submit" className="btn btn-lg btn-block" disabled={saving}>
                {saving && <span className="spinner" aria-hidden="true" />}
                {saving ? 'Saving…' : 'Set password and sign in'}
              </button>
            </>
          )}

          <p className="muted" style={{ textAlign: 'center', fontSize: '0.88rem' }}>
            Have a temporary password? <Link to="/login" className="link">Sign in with it</Link>
          </p>
        </form>
      </div>
    </div>
  )
}

export default SetPasswordPage
