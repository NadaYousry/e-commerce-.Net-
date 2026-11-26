import { useEffect, useState } from 'react'
import { apiRequest, formatDate, toQueryString } from '../api'
import AdminLayout from '../components/AdminLayout'
import FormField from '../components/FormField'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { Alert, EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import Modal from '../components/ui/Modal'
import { useToast } from '../components/ui/Toast'
import { ROLE_ACCESS, STAFF_ROLES, withArticle } from '../roles'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'
import { useForm } from '../useForm'
import { validateUserDetails } from '../validation'

function EditUserForm({ user, onSaved, onCancel }) {
  const { token } = useStore()
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(
    { displayName: user.displayName, email: user.email },
    validateUserDetails,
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
      // Only the name can change: the email is fixed once the account exists.
      onSaved(await apiRequest(`/api/admin/users/${user.id}`, { method: 'PUT', token, body: { displayName: values.displayName } }))
    } catch (error) {
      setStatus(applyServerError(error))
      setSaving(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })

  return (
    <form onSubmit={handleSubmit} noValidate>
      <div className="dialog-body form-grid">
        <FormField label="Name" required maxLength={60} autoFocus {...fieldProps('displayName')} />
        <FormField label="Email" type="email" required disabled readOnly hint="The email can’t be changed." {...fieldProps('email')} />
        {status && <Alert tone="error">{status}</Alert>}
      </div>
      <div className="dialog-actions">
        <button type="button" className="btn btn-secondary" onClick={onCancel} disabled={saving}>Cancel</button>
        <button type="submit" className="btn" disabled={saving}>
          {saving && <span className="spinner" aria-hidden="true" />}
          {saving ? 'Saving…' : 'Save changes'}
        </button>
      </div>
    </form>
  )
}

function AdminUsers() {
  const { token, user: currentUser } = useStore()
  const confirm = useConfirm()
  const toast = useToast()
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const { search: locationSearch } = useRouter()
  const [roleFilter, setRoleFilter] = useState(() => new URLSearchParams(locationSearch).get('role') ?? '')
  const [editing, setEditing] = useState(null)

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 300)
    return () => clearTimeout(timer)
  }, [search])

  const roles = useApiQuery('/api/admin/roles', { token }).data ?? []
  // Staff can be switched between Admin and Editor. Customers keep their role: they're never turned into staff.
  const assignableRoles = roles.filter((role) => role.isAssignable)
  const usersQuery = useApiQuery(`/api/admin/users${toQueryString({ search: debouncedSearch, role: roleFilter })}`, { token })
  const users = usersQuery.data
  const setUsers = usersQuery.setData

  const replaceUser = (updated) => setUsers((current) => current.map((item) => (item.id === updated.id ? updated : item)))
  const isSelf = (user) => user.email.toLowerCase() === currentUser?.email?.toLowerCase()

  async function handleRoleChange(user, role) {
    let updated
    const changed = await confirm({
      title: `Make ${user.displayName} ${withArticle(role)}?`,
      message: `${role} accounts have ${ROLE_ACCESS[role] ?? 'the permissions of this role'}. ${user.displayName} will be signed out and must sign in again.`,
      confirmLabel: `Change to ${role}`,
      busyLabel: 'Saving…',
      tone: role === 'Admin' ? undefined : 'danger',
      icon: 'shield',
      action: async () => {
        updated = await apiRequest(`/api/admin/users/${user.id}/role`, { method: 'PUT', token, body: { role } })
      },
    })
    if (changed) {
      replaceUser(updated)
      toast.success(`${updated.displayName} is now ${withArticle(updated.role)}.`)
    }
  }

  async function handleResendInvitation(user) {
    let updated
    const sent = await confirm({
      title: `Resend ${user.displayName}’s invitation?`,
      message: `${user.displayName} gets a new email with a link to set their password. Links from earlier invitation emails stop working.`,
      confirmLabel: 'Resend invitation',
      busyLabel: 'Sending…',
      icon: 'refresh',
      action: async () => {
        updated = await apiRequest(`/api/admin/users/${user.id}/invitation`, { method: 'POST', token })
      },
    })
    if (sent) {
      replaceUser(updated)
      toast.success(`A new invitation is on its way to ${updated.email}.`)
    }
  }

  async function handleStatusChange(user) {
    const activate = !user.isActive
    let updated
    const changed = await confirm({
      title: activate ? `Reactivate ${user.displayName}?` : `Deactivate ${user.displayName}?`,
      message: activate
        ? 'They will be able to sign in again.'
        : 'They will be signed out right away and won’t be able to sign in until reactivated. Their orders are kept.',
      confirmLabel: activate ? 'Reactivate' : 'Deactivate',
      busyLabel: 'Saving…',
      tone: activate ? undefined : 'danger',
      icon: activate ? 'checkCircle' : 'ban',
      action: async () => {
        updated = await apiRequest(`/api/admin/users/${user.id}/status`, { method: 'PUT', token, body: { isActive: activate } })
      },
    })
    if (changed) {
      replaceUser(updated)
      toast.success(`${updated.displayName} was ${updated.isActive ? 'reactivated' : 'deactivated'}.`)
    }
  }

  const filtering = Boolean(debouncedSearch || roleFilter)

  return (
    <>
      <div className="page-header">
        <div>
          <h1>Users</h1>
          <p className="muted">Add admins and editors, assign staff roles and control who can sign in. Customers sign up on the store.</p>
        </div>
        <Link to="/admin/users/new" className="btn"><Icon name="plus" size={16} /> Add staff user</Link>
      </div>

      {usersQuery.error ? (
        <ErrorState message={usersQuery.error.message} onRetry={usersQuery.reload} />
      ) : (
        <section className="card card-flush">
          <div className="toolbar">
            <label className="input-with-icon">
              <span className="sr-only">Search users</span>
              <Icon name="search" size={18} />
              <input className="input" type="search" placeholder="Search by name or email" value={search} onChange={(event) => setSearch(event.target.value)} />
            </label>
            <label>
              <span className="sr-only">Filter by role</span>
              <select className="input" value={roleFilter} onChange={(event) => setRoleFilter(event.target.value)}>
                <option value="">All roles</option>
                {roles.map((role) => <option key={role.id} value={role.name}>{role.name} ({role.userCount})</option>)}
              </select>
            </label>
          </div>

          {users?.length === 0 ? (
            <EmptyState icon="users" title={filtering ? 'No users match' : 'No users yet'}>
              {filtering ? 'Try a different name, email or role.' : 'Users who register or are added here will appear in this list.'}
            </EmptyState>
          ) : (
            <div className="table-scroll">
              <table className="table">
                <thead>
                  <tr>
                    <th>User</th>
                    <th>Role</th>
                    <th>Status</th>
                    <th>Joined</th>
                    <th className="num">Orders</th>
                    <th><span className="sr-only">Actions</span></th>
                  </tr>
                </thead>
                <tbody>
                  {!users ? (
                    Array.from({ length: 4 }, (_, row) => (
                      <tr key={row} aria-hidden="true">
                        <td><Skeleton width={220} height={36} /></td><td><Skeleton width={110} height={32} /></td>
                        <td><Skeleton width={60} /></td><td><Skeleton width={90} /></td><td><Skeleton width={20} /></td><td />
                      </tr>
                    ))
                  ) : users.map((user) => {
                    const self = isSelf(user)
                    return (
                      <tr key={user.id}>
                        <td>
                          <div className="cell-media">
                            <span className="avatar" aria-hidden="true">{user.displayName.charAt(0)}</span>
                            <div>
                              <strong>{user.displayName}{self && <span className="subtle"> (you)</span>}</strong>
                              <span className="muted">{user.email}</span>
                            </div>
                          </div>
                        </td>
                        <td>
                          {STAFF_ROLES.includes(user.role) ? (
                            <label>
                              <span className="sr-only">Role for {user.displayName}</span>
                              <select
                                className="input"
                                style={{ minHeight: 36, padding: '6px 10px', width: 'auto' }}
                                value={user.role}
                                disabled={self}
                                title={self ? 'You can’t change your own role.' : undefined}
                                onChange={(event) => handleRoleChange(user, event.target.value)}
                              >
                                {!assignableRoles.some((role) => role.name === user.role) && <option value={user.role}>{user.role}</option>}
                                {assignableRoles.map((role) => <option key={role.id} value={role.name}>{role.name}</option>)}
                              </select>
                            </label>
                          ) : (
                            <span className="badge" title="Customer accounts can’t be turned into staff accounts.">{user.role}</span>
                          )}
                        </td>
                        <td>
                          <span className={user.isActive ? 'badge badge-success' : 'badge badge-danger'}>{user.isActive ? 'Active' : 'Deactivated'}</span>
                          {user.invitationPending && (
                            <span className="badge badge-warning" style={{ marginLeft: 6 }} title="They haven’t set their own password yet.">
                              <Icon name="clock" size={12} /> Invitation pending
                            </span>
                          )}
                        </td>
                        <td className="muted">{formatDate(user.createdAtUtc)}</td>
                        <td className="num">{user.orderCount}</td>
                        <td>
                          <div className="table-actions">
                            <button type="button" className="btn btn-secondary btn-sm" onClick={() => setEditing(user)}>
                              <Icon name="edit" size={15} /> Edit
                            </button>
                            {user.invitationPending && user.isActive && (
                              <button type="button" className="btn btn-ghost btn-sm" onClick={() => handleResendInvitation(user)}>
                                <Icon name="refresh" size={15} /> Resend invite
                              </button>
                            )}
                            <button
                              type="button"
                              className={user.isActive ? 'btn btn-danger-ghost btn-sm' : 'btn btn-ghost btn-sm'}
                              onClick={() => handleStatusChange(user)}
                              disabled={self}
                              title={self ? 'You can’t deactivate your own account.' : undefined}
                            >
                              <Icon name={user.isActive ? 'ban' : 'checkCircle'} size={15} /> {user.isActive ? 'Deactivate' : 'Reactivate'}
                            </button>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      <Modal open={editing !== null} onClose={() => setEditing(null)} title="Edit user">
        {editing && (
          <EditUserForm
            key={editing.id}
            user={editing}
            onCancel={() => setEditing(null)}
            onSaved={(updated) => {
              replaceUser(updated)
              setEditing(null)
              toast.success(`${updated.displayName} was updated.`)
            }}
          />
        )}
      </Modal>
    </>
  )
}

function AdminUsersPage() {
  return (
    <AdminLayout>
      <div className="page">
        <AdminUsers />
      </div>
    </AdminLayout>
  )
}

export default AdminUsersPage
