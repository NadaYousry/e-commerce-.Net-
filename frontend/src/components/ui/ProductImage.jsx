import { useState } from 'react'
import { imageUrl } from '../../api'
import Icon from './Icon'

/** Product image with a neutral placeholder when there is no image or it fails to load. */
function ProductImage({ src, alt = '', className, iconSize = 28, ...props }) {
  const [failedSrc, setFailedSrc] = useState(null)

  if (!src || failedSrc === src) {
    return <div className={`image-placeholder ${className ?? ''}`} role={alt ? 'img' : undefined} aria-label={alt || undefined}><Icon name="image" size={iconSize} /></div>
  }

  return <img src={imageUrl(src)} alt={alt} className={className} onError={() => setFailedSrc(src)} {...props} />
}

export default ProductImage
