import { useState } from 'react'
import { apiRequest } from '../api'
import AdminLayout from '../components/AdminLayout'
import FormField from '../components/FormField'
import { Alert } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import { useToast } from '../components/ui/Toast'
import { ROLE_HINTS, STAFF_ROLES, withArticle } from '../roles'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'
import { useForm } from '../useForm'
import { PASSWORD_RULES, validateNewUser } from '../validation'

const emptyUser = {
  displayName: '',
  email: '',
  password: '',
  role: 'Editor',
}

function UserForm() {
  const { token } = useStore()
  const { navigate } = useRouter()
  const toast = useToast()
  // Only staff roles: customers create their own accounts on the store (the API rejects Customer here).
  const roles = (useApiQuery('/api/admin/roles', { token }).data ?? []).filter((role) => role.isAssignable)
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(emptyUser, validateNewUser)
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
      const created = await apiRequest('/api/admin/users', { method: 'POST', token, body: values })
      toast.success(`${created.displayName} was added as ${withArticle(created.role)}. An invitation email is on its way to ${created.email}.`)
      navigate('/admin/users')
    } catch (error) {
      setStatus(applyServerError(error))
      setSaving(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })

  return (
    <form className="card form-grid" style={{ maxWidth: 620 }} onSubmit={handleSubmit} noValidate>
      <FormField label="Name" required autoComplete="off" maxLength={60} {...fieldProps('displayName')} />
      <FormField label="Email" type="email" required autoComplete="off" {...fieldProps('email')} />
      <FormField
        label="Temporary password"
        type="password"
        required
        autoComplete="new-password"
        hint="We email them a link to set their own password. If they sign in with this one instead, they must change it first."
        {...fieldProps('password')}
      />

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

      <FormField label="Role" as="select" required hint={ROLE_HINTS[values.role]} {...fieldProps('role')}>
        {roles.length === 0 && STAFF_ROLES.map((role) => <option key={role} value={role}>{role}</option>)}
        {roles.map((role) => <option key={role.id} value={role.name}>{role.name}</option>)}
      </FormField>

      {status && <Alert tone="error">{status}</Alert>}

      <div className="form-actions">
        <Link to="/admin/users" className="btn btn-ghost">Cancel</Link>
        <button type="submit" className="btn" disabled={saving}>
          {saving && <span className="spinner" aria-hidden="true" />}
          {saving ? 'Creating…' : 'Create user'}
        </button>
      </div>
    </form>
  )
}

function AdminUserFormPage() {
  return (
    <AdminLayout>
      <div className="page">
        <Link to="/admin/users" className="back-link"><Icon name="arrowLeft" size={16} /> Users</Link>
        <div className="page-header">
          <div>
            <h1>New staff user</h1>
            <p className="muted">Create an admin or editor account and email them an invitation. Customers don’t need one here: they sign up on the store.</p>
          </div>
        </div>
        <UserForm />
      </div>
    </AdminLayout>
  )
}

export default AdminUserFormPage
