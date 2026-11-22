import { useEffect, useState } from 'react'
import { apiRequest, discountLabel, toQueryString } from '../api'
import AdminLayout from '../components/AdminLayout'
import { useConfirm } from '../components/ui/ConfirmDialog'
import { EmptyState, ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import Price from '../components/ui/Price'
import ProductImage from '../components/ui/ProductImage'
import { useToast } from '../components/ui/Toast'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

function TableSkeleton({ rows = 5, columns = 6 }) {
  return Array.from({ length: rows }, (_, row) => (
    <tr key={row} aria-hidden="true">
      {Array.from({ length: columns }, (_, column) => (
        <td key={column}><Skeleton height={column === 0 ? 40 : 14} width={column === 0 ? 200 : 70} /></td>
      ))}
    </tr>
  ))
}

function AdminProductsList() {
  const { token } = useStore()
  const confirm = useConfirm()
  const toast = useToast()
  const [search, setSearch] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const { search: locationSearch } = useRouter()
  const [categoryId, setCategoryId] = useState(() => new URLSearchParams(locationSearch).get('categoryId') ?? '')

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search.trim()), 300)
    return () => clearTimeout(timer)
  }, [search])

  const categories = useApiQuery('/api/admin/categories', { token }).data ?? []
  const productsQuery = useApiQuery(`/api/admin/products${toQueryString({ search: debouncedSearch, categoryId })}`, { token })
  const products = productsQuery.loading ? null : (productsQuery.data ?? [])
  const error = productsQuery.error?.message ?? ''
  const setProducts = productsQuery.setData

  async function handleDelete(product) {
    const deleted = await confirm({
      title: `Delete “${product.name}”?`,
      message: 'The product and all of its images will be permanently removed. Products that appear in orders can’t be deleted. Mark them inactive instead.',
      confirmLabel: 'Delete product',
      busyLabel: 'Deleting…',
      tone: 'danger',
      icon: 'trash',
      action: () => apiRequest(`/api/admin/products/${product.id}`, { method: 'DELETE', token }),
    })

    if (deleted) {
      setProducts((current) => current.filter((item) => item.id !== product.id))
      toast.success(`“${product.name}” was deleted.`)
    }
  }

  const filtering = Boolean(debouncedSearch || categoryId)

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <h1>Products</h1>
          <p className="muted">Manage your catalog, pricing, offers and stock.</p>
        </div>
        <Link to="/admin/products/new" className="btn"><Icon name="plus" size={16} /> Add product</Link>
      </div>

      {error ? (
        <ErrorState message={error} onRetry={productsQuery.reload} />
      ) : (
        <section className="card card-flush">
          <div className="toolbar">
            <label className="input-with-icon">
              <span className="sr-only">Search products</span>
              <Icon name="search" size={18} />
              <input className="input" type="search" placeholder="Search by name" value={search} onChange={(event) => setSearch(event.target.value)} />
            </label>
            <label>
              <span className="sr-only">Filter by category</span>
              <select className="input" value={categoryId} onChange={(event) => setCategoryId(event.target.value)}>
                <option value="">All categories</option>
                {categories.map((category) => <option key={category.id} value={category.id}>{category.name}</option>)}
              </select>
            </label>
          </div>

          {products?.length === 0 ? (
            <EmptyState
              icon="box"
              title={filtering ? 'No products match' : 'No products yet'}
              action={!filtering && <Link to="/admin/products/new" className="btn">Add your first product</Link>}
            >
              {filtering ? 'Try a different search or category.' : 'Products you add will appear here and in the store.'}
            </EmptyState>
          ) : (
            <div className="table-scroll">
              <table className="table">
                <thead>
                  <tr>
                    <th>Product</th>
                    <th>Category</th>
                    <th>Price</th>
                    <th className="num">Stock</th>
                    <th>Status</th>
                    <th><span className="sr-only">Actions</span></th>
                  </tr>
                </thead>
                <tbody>
                  {products === null ? <TableSkeleton /> : products.map((product) => (
                    <tr key={product.id}>
                      <td>
                        <div className="cell-media">
                          <ProductImage className="thumb" src={product.primaryImageUrl} iconSize={18} />
                          <div>
                            <strong>{product.name}</strong>
                            <span className="subtle">#{product.id}</span>
                          </div>
                        </div>
                      </td>
                      <td>{product.category.name}</td>
                      <td>
                        <div className="stack-sm">
                          <Price price={product.price} finalPrice={product.finalPrice} />
                          {product.isOnSale && <span><span className="badge badge-accent">{discountLabel(product)}</span></span>}
                        </div>
                      </td>
                      <td className="num">
                        {product.stockQuantity === 0
                          ? <span className="badge badge-danger">Out of stock</span>
                          : product.stockQuantity <= 3
                            ? <span className="badge badge-warning">{product.stockQuantity} left</span>
                            : product.stockQuantity}
                      </td>
                      <td>
                        <span className={product.isActive ? 'badge badge-success' : 'badge'}>{product.isActive ? 'Active' : 'Hidden'}</span>
                      </td>
                      <td>
                        <div className="table-actions">
                          <Link to={`/admin/products/${product.id}/edit`} className="btn btn-secondary btn-sm"><Icon name="edit" size={15} /> Edit</Link>
                          <button type="button" className="btn btn-danger-ghost btn-sm btn-icon" onClick={() => handleDelete(product)} aria-label={`Delete ${product.name}`}>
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
      )}
    </div>
  )
}

function AdminProductsPage() {
  return (
    <AdminLayout>
      <AdminProductsList />
    </AdminLayout>
  )
}

export default AdminProductsPage
