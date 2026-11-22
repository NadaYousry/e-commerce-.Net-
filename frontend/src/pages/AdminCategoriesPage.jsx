import { useState } from 'react'
import { apiRequest } from '../api'
import AdminLayout from '../components/AdminLayout'
import FormField from '../components/FormField'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { Alert, EmptyState, ErrorState, PageLoader } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import Modal from '../components/ui/Modal'
import { useToast } from '../components/ui/Toast'
import { Link } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'
import { useForm } from '../useForm'
import { validateCategory } from '../validation'

function CategoryForm({ category, onSaved, onCancel }) {
  const { token } = useStore()
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(
    { name: category?.name ?? '', description: category?.description ?? '' },
    validateCategory,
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
      const saved = await apiRequest(category ? `/api/admin/categories/${category.id}` : '/api/admin/categories', {
        method: category ? 'PUT' : 'POST',
        token,
        // Trimming and blank-to-null normalization also happen on the server.
        body: { name: values.name, description: values.description.trim() || null },
      })
      onSaved(saved)
    } catch (error) {
      setStatus(applyServerError(error))
      setSaving(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })

  return (
    <form onSubmit={handleSubmit} noValidate>
      <div className="dialog-body form-grid">
        <FormField label="Name" required maxLength={100} autoFocus {...fieldProps('name')} />
        <FormField label="Description" as="textarea" rows={3} maxLength={500} {...fieldProps('description')} />
        {status && <Alert tone="error">{status}</Alert>}
      </div>
      <div className="dialog-actions">
        <button type="button" className="btn btn-secondary" onClick={onCancel} disabled={saving}>Cancel</button>
        <button type="submit" className="btn" disabled={saving}>
          {saving && <span className="spinner" aria-hidden="true" />}
          {saving ? 'Saving…' : category ? 'Save changes' : 'Create category'}
        </button>
      </div>
    </form>
  )
}

function AdminCategories() {
  const { token } = useStore()
  const confirm = useConfirm()
  const toast = useToast()
  const { data: categories, error, reload, setData: setCategories } = useApiQuery('/api/admin/categories', { token })
  const [editing, setEditing] = useState(null) // null = closed, {} = new, category = edit

  function handleSaved(saved) {
    const isNew = !editing?.id
    setCategories((current) => {
      const next = isNew ? [...current, saved] : current.map((item) => (item.id === saved.id ? saved : item))
      return next.sort((a, b) => a.name.localeCompare(b.name))
    })
    setEditing(null)
    toast.success(isNew ? `Category “${saved.name}” created.` : `Category “${saved.name}” updated.`)
  }

  async function handleDelete(category) {
    const deleted = await confirm({
      title: `Delete “${category.name}”?`,
      message: 'Shoppers will no longer see this category. Categories that still contain products can’t be deleted.',
      confirmLabel: 'Delete category',
      busyLabel: 'Deleting…',
      tone: 'danger',
      icon: 'trash',
      action: () => apiRequest(`/api/admin/categories/${category.id}`, { method: 'DELETE', token }),
    })
    if (deleted) {
      setCategories((current) => current.filter((item) => item.id !== category.id))
      toast.success(`Category “${category.name}” deleted.`)
    }
  }

  if (error) {
    return <ErrorState message={error.message} onRetry={reload} />
  }

  if (!categories) {
    return <PageLoader label="Loading categories…" />
  }

  return (
    <>
      <div className="page-header">
        <div>
          <h1>Categories</h1>
          <p className="muted">Group products so shoppers can browse and filter the store.</p>
        </div>
        <button type="button" className="btn" onClick={() => setEditing({})}><Icon name="plus" size={16} /> Add category</button>
      </div>

      <section className="card card-flush">
        {categories.length === 0 ? (
          <EmptyState icon="tag" title="No categories yet" action={<button type="button" className="btn" onClick={() => setEditing({})}>Add a category</button>}>
            Every product belongs to a category.
          </EmptyState>
        ) : (
          <div className="table-scroll">
            <table className="table">
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Description</th>
                  <th className="num">Products</th>
                  <th><span className="sr-only">Actions</span></th>
                </tr>
              </thead>
              <tbody>
                {categories.map((category) => (
                  <tr key={category.id}>
                    <td><strong>{category.name}</strong></td>
                    <td className="muted">{category.description ?? '—'}</td>
                    <td className="num">
                      {category.productCount > 0
                        ? <Link to={`/admin/products?categoryId=${category.id}`} className="link">{category.productCount}</Link>
                        : 0}
                    </td>
                    <td>
                      <div className="table-actions">
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => setEditing(category)}>
                          <Icon name="edit" size={15} /> Edit
                        </button>
                        <button
                          type="button"
                          className="btn btn-danger-ghost btn-sm btn-icon"
                          onClick={() => handleDelete(category)}
                          aria-label={`Delete ${category.name}`}
                          title={category.productCount > 0 ? 'Move its products to another category first' : 'Delete category'}
                        >
                          <Icon name="trash" size={16} />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <Modal open={editing !== null} onClose={() => setEditing(null)} title={editing?.id ? 'Edit category' : 'New category'}>
        {editing !== null && (
          <CategoryForm key={editing.id ?? 'new'} category={editing.id ? editing : null} onSaved={handleSaved} onCancel={() => setEditing(null)} />
        )}
      </Modal>
    </>
  )
}

function AdminCategoriesPage() {
  return (
    <AdminLayout>
      <div className="page">
        <AdminCategories />
      </div>
    </AdminLayout>
  )
}

export default AdminCategoriesPage
