import { useState } from 'react'
import { discountLabel, formatPrice } from '../api'
import { ErrorState, Skeleton } from '../components/ui/Feedback'
import Icon from '../components/ui/Icon'
import ImageCarousel from '../components/ui/ImageCarousel'
import Price from '../components/ui/Price'
import { useToast } from '../components/ui/Toast'
import { Link } from '../router'
import { useStore } from '../store'
import { useApiQuery } from '../useApiQuery'

function ProductDetailsSkeleton() {
  return (
    <div className="product-detail" aria-hidden="true">
      <Skeleton height="auto" radius={18} style={{ aspectRatio: '1 / 1' }} />
      <div className="product-detail-info">
        <Skeleton width="30%" height={12} />
        <Skeleton width="80%" height={36} />
        <Skeleton width="40%" height={28} />
        <Skeleton height={80} />
        <Skeleton height={52} radius={999} />
      </div>
    </div>
  )
}

function ProductDetailsPage({ productId }) {
  const { addToCart, cartLines } = useStore()
  const toast = useToast()
  const { data: product, error, reload } = useApiQuery(`/api/products/${productId}`)
  const [quantity, setQuantity] = useState(1)
  const [adding, setAdding] = useState(false)

  const backLink = <Link to="/" className="back-link"><Icon name="arrowLeft" size={16} /> Back to shop</Link>

  if (error) {
    return (
      <div className="page">
        {backLink}
        {error.status === 404 ? (
          <ErrorState title="Product not found" message="This product doesn’t exist or is no longer available." />
        ) : (
          <ErrorState title="Couldn’t load this product" message={error.message} onRetry={reload} />
        )}
      </div>
    )
  }

  if (!product) {
    return <div className="page">{backLink}<ProductDetailsSkeleton /></div>
  }

  const inCart = cartLines.find((line) => line.productId === product.id)?.quantity ?? 0
  const canAdd = Math.max(0, product.stockQuantity - inCart)
  const outOfStock = !product.isInStock
  const lowStock = !outOfStock && product.stockQuantity <= 5

  async function handleAdd() {
    setAdding(true)
    try {
      const updated = await addToCart(product, quantity)
      // The server caps the quantity at the stock and says so in a notice.
      if (updated.notices.length > 0) {
        updated.notices.forEach((notice) => toast.info(notice))
      } else {
        toast.success(`${quantity} × ${product.name} added to your cart.`)
      }
      setQuantity(1)
    } catch (error) {
      toast.error(error.message)
      reload()
    } finally {
      setAdding(false)
    }
  }

  return (
    <div className="page">
      {backLink}

      <div className="product-detail">
        <ImageCarousel images={product.images} alt={product.name} />

        <div className="product-detail-info">
          <div className="row">
            <Link to={`/?categoryId=${product.category.id}`} className="eyebrow">{product.category.name}</Link>
            {product.isOnSale && <span className="badge badge-sale">{discountLabel(product)}</span>}
            {outOfStock && <span className="badge badge-dark">Out of stock</span>}
          </div>

          <h1>{product.name}</h1>
          <Price price={product.price} finalPrice={product.finalPrice} size="lg" />
          {product.isOnSale && (
            <p className="muted">You save {formatPrice(product.price - product.finalPrice)}.</p>
          )}

          <p className="product-detail-description">{product.description}</p>

          <span className="stock-line">
            <span className={`stock-dot ${outOfStock ? 'is-out' : lowStock ? 'is-low' : ''}`} aria-hidden="true" />
            {outOfStock ? 'Currently out of stock' : lowStock ? `Only ${product.stockQuantity} left` : 'In stock, ready to ship'}
          </span>

          {outOfStock ? (
            <button type="button" className="btn btn-lg" disabled>Sold out</button>
          ) : (
            <div className="purchase-row">
              <div className="qty-stepper" role="group" aria-label="Quantity">
                <button type="button" onClick={() => setQuantity((q) => Math.max(1, q - 1))} disabled={quantity <= 1} aria-label="Decrease quantity">
                  <Icon name="minus" size={16} />
                </button>
                <output aria-live="polite">{quantity}</output>
                <button type="button" onClick={() => setQuantity((q) => Math.min(canAdd, q + 1))} disabled={quantity >= canAdd} aria-label="Increase quantity">
                  <Icon name="plus" size={16} />
                </button>
              </div>
              <button type="button" className="btn btn-lg" onClick={handleAdd} disabled={canAdd === 0 || adding}>
                {adding ? <span className="spinner" aria-hidden="true" /> : <Icon name="bag" size={18} />}
                {' '}{canAdd === 0 ? 'All stock is in your cart' : 'Add to cart'}
              </button>
            </div>
          )}

          {inCart > 0 && (
            <p className="muted">
              {inCart} in your cart · <Link to="/cart" className="link">View cart</Link>
            </p>
          )}

          <div className="perks">
            <div><Icon name="truck" size={18} /> Delivery to Egypt and the Gulf, fee shown at checkout</div>
            <div><Icon name="shield" size={18} /> Secure checkout, pay by card or cash on delivery</div>
          </div>
        </div>
      </div>
    </div>
  )
}

export default ProductDetailsPage
