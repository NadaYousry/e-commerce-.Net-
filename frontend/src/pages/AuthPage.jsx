import { useState } from 'react'
import { apiRequest } from '../api'
import FormField from '../components/FormField'
import { Alert } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { useToast } from '../components/ui/Toast'
import { STORE_NAME } from '../config'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useForm } from '../useForm'
import { PASSWORD_RULES, validateLogin, validateRegister } from '../validation'

const initialForm = {
  displayName: '',
  email: '',
  password: '',
  confirmPassword: '',
}

// Only same-site relative paths, and never a dashboard page for a customer.
function safeRedirect(search, isStaff) {
  const redirect = new URLSearchParams(search).get('redirect')
  const valid = redirect && redirect.startsWith('/') && !redirect.startsWith('//') && !redirect.startsWith('/login') && !redirect.startsWith('/register')
  if (isStaff) {
    return valid && redirect.startsWith('/admin') ? redirect : '/admin'
  }
  return valid && !redirect.startsWith('/admin') ? redirect : '/'
}

function AuthPage({ mode }) {
  const { signIn } = useStore()
  const toast = useToast()
  const { search, navigate } = useRouter()
  const isLogin = mode === 'login'
  const expired = new URLSearchParams(search).get('expired') === '1'
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(
    isLogin ? { email: '', password: '' } : initialForm,
    isLogin ? validateLogin : validateRegister,
  )
  const [status, setStatus] = useState('')
  const [loading, setLoading] = useState(false)

  async function handleAuth(event) {
    event.preventDefault()
    setStatus('')

    if (!validateAll(event.currentTarget)) {
      return
    }

    setLoading(true)

    try {
      const body = isLogin
        ? { email: values.email, password: values.password }
        : { displayName: values.displayName, email: values.email, password: values.password }

      const data = await apiRequest(`/api/auth/${isLogin ? 'login' : 'register'}`, { method: 'POST', body })

      signIn(data)
      // The server merged this browser's guest cart into the account and reports any adjustments.
      data.cartNotices?.forEach((notice) => toast.info(notice))
      navigate(safeRedirect(search, data.roles?.some((role) => role === 'Admin' || role === 'Editor')), { replace: true })
    } catch (error) {
      setStatus(applyServerError(error))
      setLoading(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })
  // Keep ?redirect= when switching between the two tabs, but drop the "expired" notice.
  const params = new URLSearchParams(search)
  params.delete('expired')
  const carry = params.toString() ? `?${params}` : ''

  return (
    <div className="auth-layout">
      <form onSubmit={handleAuth} className="card auth-card" noValidate>
        <div className="stack-sm">
          <span className="eyebrow">{STORE_NAME}</span>
          <h1>{isLogin ? 'Welcome back' : 'Create your account'}</h1>
          <p className="muted">{isLogin ? 'Sign in to check out and track your orders.' : 'It only takes a minute. Your cart comes with you.'}</p>
        </div>

        <nav className="segmented segmented-block" aria-label="Sign in or register">
          <Link to={`/login${carry}`} aria-current={isLogin ? 'page' : undefined}>Sign in</Link>
          <Link to={`/register${carry}`} aria-current={!isLogin ? 'page' : undefined}>Register</Link>
        </nav>

        {expired && isLogin && !status && (
          <Alert tone="warning">Your session has ended. Please sign in again to continue.</Alert>
        )}
        {status && <Alert tone="error">{status}</Alert>}

        <div className="form-grid">
          {!isLogin && (
            <FormField label="Name" required autoComplete="name" maxLength={60} {...fieldProps('displayName')} />
          )}

          <FormField label="Email" type="email" required autoComplete="email" {...fieldProps('email')} />

          <FormField
            label="Password"
            type="password"
            required
            autoComplete={isLogin ? 'current-password' : 'new-password'}
            {...fieldProps('password')}
          />

          {!isLogin && (
            <ul className="password-rules" aria-label="Password requirements">
              {PASSWORD_RULES.map((rule) => {
                const met = rule.test(values.password)
                return (
                  <li key={rule.label} className={met ? 'met' : ''}>
                    <Icon name={met ? 'check' : 'minus'} size={14} /> {rule.label}
                  </li>
                )
              })}
            </ul>
          )}

          {!isLogin && (
            <FormField label="Confirm password" type="password" required autoComplete="new-password" {...fieldProps('confirmPassword')} />
          )}
        </div>

        <button type="submit" className="btn btn-lg btn-block" disabled={loading}>
          {loading && <span className="spinner" aria-hidden="true" />}
          {loading ? 'Please wait…' : isLogin ? 'Sign in' : 'Create account'}
        </button>

        <p className="muted" style={{ textAlign: 'center', fontSize: '0.88rem' }}>
          {isLogin ? 'New here? ' : 'Already have an account? '}
          <Link to={`${isLogin ? '/register' : '/login'}${carry}`} className="link">{isLogin ? 'Create an account' : 'Sign in'}</Link>
        </p>
      </form>
    </div>
  )
}

export default AuthPage
