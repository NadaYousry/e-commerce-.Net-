import { discountLabel } from '../api'
import { Link } from '../router'
import Icon from './ui/Icon'
import Price from './ui/Price'
import ProductImage from './ui/ProductImage'

function ProductCard({ product, onAdd }) {
  const outOfStock = !product.isInStock

  return (
    <article className={outOfStock ? 'product-card is-out-of-stock' : 'product-card'}>
      <div className="product-card-media">
        <ProductImage src={product.primaryImageUrl} loading="lazy" iconSize={32} />
        <div className="product-card-badges">
          {outOfStock && <span className="badge badge-dark">Out of stock</span>}
          {product.isOnSale && <span className="badge badge-sale">{discountLabel(product)}</span>}
          {!outOfStock && product.stockQuantity <= 3 && <span className="badge badge-warning">Only {product.stockQuantity} left</span>}
        </div>
      </div>

      <div className="product-card-body">
        <span className="product-card-category">{product.category.name}</span>
        <h3 className="product-card-title">
          <Link to={`/products/${product.id}`}>{product.name}</Link>
        </h3>
        <div className="product-card-footer">
          <Price price={product.price} finalPrice={product.finalPrice} />
          <button
            type="button"
            className="btn btn-sm btn-secondary"
            onClick={() => onAdd(product)}
            disabled={outOfStock}
            aria-label={outOfStock ? `${product.name} is out of stock` : `Add ${product.name} to cart`}
          >
            {outOfStock ? 'Sold out' : <><Icon name="plus" size={15} /> Add</>}
          </button>
        </div>
      </div>
    </article>
  )
}

export function ProductCardSkeleton() {
  return (
    <div className="product-card" aria-hidden="true">
      <span className="skeleton" style={{ aspectRatio: '4 / 5', borderRadius: 0 }} />
      <div className="product-card-body">
        <span className="skeleton" style={{ width: '40%', height: 10 }} />
        <span className="skeleton" style={{ width: '80%', height: 16 }} />
        <div className="product-card-footer">
          <span className="skeleton" style={{ width: 80, height: 18 }} />
          <span className="skeleton" style={{ width: 64, height: 34, borderRadius: 999 }} />
        </div>
      </div>
    </div>
  )
}

export default ProductCard
