import { formatPrice } from '../../api'

/** Shows the selling price, plus the struck-through original when the product is discounted. */
function Price({ price, finalPrice, size, className = '' }) {
  const current = finalPrice ?? price
  const onSale = finalPrice != null && finalPrice < price

  return (
    <span className={`price ${size === 'lg' ? 'price-lg' : ''} ${className}`}>
      <span className={onSale ? 'price-current is-sale' : 'price-current'}>
        {onSale && <span className="sr-only">Sale price </span>}
        {formatPrice(current)}
      </span>
      {onSale && (
        <s className="price-original">
          <span className="sr-only">Original price </span>
          {formatPrice(price)}
        </s>
      )}
    </span>
  )
}


export default Price
