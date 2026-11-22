import { useState } from 'react'
import { apiRequest, formatPrice, imageUrl } from '../api'
import AdminLayout from '../components/AdminLayout'
import FormField from '../components/FormField'
import PendingImageUploader from '../components/PendingImageUploader'
import ProductImageManager from '../components/ProductImageManager'
import { Alert, ErrorState, PageLoader } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import Price from '../components/ui/Price'
import { useToast } from '../components/ui/Toast'
import { Link, useRouter } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'
import { useForm } from '../useForm'
import { previewFinalPrice, validateProduct } from '../validation'

const emptyProduct = {
  name: '',
  description: '',
  categoryId: '',
  price: '',
  stockQuantity: '0',
  discountType: 'none',
  discountValue: '',
  isActive: true,
}

const DISCOUNT_TYPES = [
  { value: 'none', label: 'None' },
  { value: 'percent', label: '% off' },
  { value: 'amount', label: 'Fixed amount' },
]

function toFormValues(product) {
  return {
    name: product.name,
    description: product.description,
    categoryId: String(product.category.id),
    price: String(product.price),
    stockQuantity: String(product.stockQuantity),
    discountType: product.discountPercent ? 'percent' : product.discountAmount ? 'amount' : 'none',
    discountValue: String(product.discountPercent ?? product.discountAmount ?? ''),
    isActive: product.isActive,
  }
}

function ProductForm({ product, categories }) {
  const { token } = useStore()
  const { navigate } = useRouter()
  const toast = useToast()
  const isEdit = Boolean(product)
  const { values, errors, handleChange, handleBlur, validateAll, applyServerError } = useForm(
    isEdit ? toFormValues(product) : emptyProduct,
    validateProduct,
  )
  const [images, setImages] = useState(product?.images ?? [])
  // "New product" only: images uploaded to temporary storage, waiting for the product to be created.
  const [pendingImages, setPendingImages] = useState([])
  const [primaryKey, setPrimaryKey] = useState(null)
  const [status, setStatus] = useState('')
  const [saving, setSaving] = useState(false)
  const uploadsBusy = pendingImages.some((item) => item.status === 'uploading')
  const uploadsFailed = pendingImages.some((item) => item.status === 'error')

  function setDiscountType(type) {
    handleChange({ target: { name: 'discountType', value: type, type: 'text' } })
    if (type === 'none') {
      handleChange({ target: { name: 'discountValue', value: '', type: 'text' } })
    }
  }

  async function handleSubmit(event) {
    event.preventDefault()
    setStatus('')

    if (!validateAll(event.currentTarget)) {
      return
    }

    if (uploadsBusy || uploadsFailed) {
      setStatus(uploadsBusy ? 'Please wait until the images finish uploading.' : 'Remove or replace the images that failed to upload.')
      return
    }

    setSaving(true)
    const discount = values.discountType === 'none' ? null : Number(values.discountValue)

    try {
      const saved = await apiRequest(isEdit ? `/api/admin/products/${product.id}` : '/api/admin/products', {
        method: isEdit ? 'PUT' : 'POST',
        token,
        body: {
          name: values.name,
          description: values.description,
          categoryId: Number(values.categoryId),
          price: Number(values.price),
          stockQuantity: Number(values.stockQuantity),
          discountPercent: values.discountType === 'percent' ? discount : null,
          discountAmount: values.discountType === 'amount' ? discount : null,
          isActive: values.isActive,
          // Create only: the ids of the images already uploaded, in order, and which one is the main image.
          // The server checks they belong to this admin and moves them into permanent storage with the product.
          ...(isEdit ? {} : {
            images: pendingImages.map((item) => ({ uploadId: item.uploadId, isPrimary: item.key === primaryKey })),
          }),
        },
      })

      toast.success(isEdit ? 'Product saved.' : `“${saved.name}” created.`)
      navigate('/admin/products')
    } catch (error) {
      // The API reports discount problems on DiscountPercent/DiscountAmount; show them on the one discount field.
      const fieldErrors = { ...error.fieldErrors }
      const discountError = fieldErrors.discountPercent ?? fieldErrors.discountAmount
      delete fieldErrors.discountPercent
      delete fieldErrors.discountAmount
      if (discountError) fieldErrors.discountValue = discountError
      setStatus(applyServerError({ ...error, fieldErrors }))
      setSaving(false)
    }
  }

  const fieldProps = (name) => ({ name, value: values[name], error: errors[name], onChange: handleChange, onBlur: handleBlur })
  const finalPreview = previewFinalPrice(values.price, values.discountType, values.discountValue)
  const primary = images.find((image) => image.isPrimary)
  const previewSrc = isEdit
    ? (primary ? imageUrl(primary.url) : null)
    : pendingImages.find((item) => item.key === primaryKey)?.previewUrl ?? null
  const category = categories.find((item) => String(item.id) === values.categoryId)

  return (
    <div className="form-layout">
      <div className="stack">
        <form className="card form-grid" onSubmit={handleSubmit} noValidate>
          <h3>Details</h3>
          <FormField label="Name" required maxLength={200} {...fieldProps('name')} />
          <FormField
            label="Description"
            as="textarea"
            rows={5}
            required
            maxLength={2000}
            hint={`${values.description.trim().length}/2000 characters, minimum 10.`}
            {...fieldProps('description')}
          />
          <div className="form-row">
            <FormField label="Category" as="select" required {...fieldProps('categoryId')}>
              <option value="">Choose a category</option>
              {categories.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
            </FormField>
            <FormField label="Stock quantity" required inputMode="numeric" hint="Set to 0 to show the product as sold out." {...fieldProps('stockQuantity')} />
          </div>

          <hr className="divider" />
          <h3>Pricing &amp; offer</h3>
          <div className="form-row">
            <FormField label="Price (EGP)" required inputMode="decimal" placeholder="1250.00" {...fieldProps('price')} />
            <div className="form-field">
              <span>Offer</span>
              <div className="segmented" role="group" aria-label="Offer type">
                {DISCOUNT_TYPES.map((type) => (
                  <button key={type.value} type="button" aria-pressed={values.discountType === type.value} onClick={() => setDiscountType(type.value)}>
                    {type.label}
                  </button>
                ))}
              </div>
            </div>
          </div>
          {values.discountType !== 'none' && (
            <FormField
              label={values.discountType === 'percent' ? 'Discount (%)' : 'Discount amount (EGP)'}
              required
              inputMode="decimal"
              placeholder={values.discountType === 'percent' ? '15' : '200'}
              hint={finalPreview !== null && !errors.discountValue ? `Customers will pay ${formatPrice(finalPreview)}. The server calculates the final price.` : undefined}
              {...fieldProps('discountValue')}
            />
          )}

          <label className="checkbox-row">
            <input type="checkbox" name="isActive" checked={values.isActive} onChange={handleChange} />
            Visible in the store
          </label>

          {status && <Alert tone="error">{status}</Alert>}

          <div className="form-actions">
            <Link to="/admin/products" className="btn btn-ghost">Cancel</Link>
            <button type="submit" className="btn" disabled={saving || uploadsBusy}>
              {saving && <span className="spinner" aria-hidden="true" />}
              {saving ? 'Saving…' : uploadsBusy ? 'Uploading images…' : isEdit ? 'Save changes' : 'Create product'}
            </button>
          </div>
        </form>

        <section className="card stack">
          <div className="stack-sm">
            <h3>Images</h3>
            <p className="muted">The main image is shown on product cards. Shoppers can browse all images on the product page.</p>
          </div>
          {isEdit ? (
            <ProductImageManager productId={product.id} images={images} onChange={setImages} />
          ) : (
            <PendingImageUploader items={pendingImages} onChange={setPendingImages} primaryKey={primaryKey} onPrimaryChange={setPrimaryKey} />
          )}
        </section>
      </div>

      <aside className="sticky-aside preview-card">
        <span className="eyebrow">Store preview</span>
        <article className={Number(values.stockQuantity) === 0 ? 'product-card is-out-of-stock' : 'product-card'} aria-hidden="true">
          <div className="product-card-media">
            {previewSrc ? <img src={previewSrc} alt="" /> : <div className="image-placeholder"><Icon name="image" size={32} /></div>}
            <div className="product-card-badges">
              {Number(values.stockQuantity) === 0 && <span className="badge badge-dark">Out of stock</span>}
              {values.discountType !== 'none' && values.discountValue && (
                <span className="badge badge-sale">{values.discountType === 'percent' ? `-${values.discountValue}%` : 'Sale'}</span>
              )}
            </div>
          </div>
          <div className="product-card-body">
            <span className="product-card-category">{category?.name ?? 'Category'}</span>
            <h3 className="product-card-title">{values.name.trim() || 'Product name'}</h3>
            <div className="product-card-footer">
              {finalPreview !== null ? <Price price={Number(values.price)} finalPrice={finalPreview} /> : <span className="subtle">Price</span>}
            </div>
          </div>
        </article>
        {!values.isActive && <Alert tone="warning">Hidden products aren’t shown in the store.</Alert>}
      </aside>
    </div>
  )
}

function AdminProductFormPage({ productId }) {
  const { token } = useStore()
  const categoriesQuery = useApiQuery('/api/admin/categories', { token })
  const productQuery = useApiQuery(productId ? `/api/admin/products/${productId}` : null, { token })
  const categories = categoriesQuery.data
  const product = productQuery.data
  const failure = productQuery.error ?? categoriesQuery.error
  const error = failure ? (failure.status === 404 ? 'This product no longer exists.' : failure.message) : ''

  return (
    <AdminLayout>
      <div className="page">
        <Link to="/admin/products" className="back-link"><Icon name="arrowLeft" size={16} /> Products</Link>
        <div className="page-header">
          <h1>{productId ? 'Edit product' : 'New product'}</h1>
        </div>
        {error ? (
          <ErrorState message={error} />
        ) : !categories || (productId && !product) ? (
          <PageLoader label="Loading product…" />
        ) : (
          <ProductForm key={productId ?? 'new'} product={product} categories={categories} />
        )}
      </div>
    </AdminLayout>
  )
}

export default AdminProductFormPage
