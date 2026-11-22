import { useState } from 'react'
import { imageUrl } from '../../api'
import Icon from './Icon'

/** Main image with previous/next buttons, a counter, thumbnails and arrow-key navigation. */
function ImageCarousel({ images, alt }) {
  const [index, setIndex] = useState(0)

  if (images.length === 0) {
    return (
      <div className="carousel-stage">
        <div className="image-placeholder"><Icon name="image" size={40} /></div>
      </div>
    )
  }

  const count = images.length
  const go = (next) => setIndex((next + count) % count)

  function handleKeyDown(event) {
    if (event.key === 'ArrowLeft') {
      event.preventDefault()
      go(index - 1)
    } else if (event.key === 'ArrowRight') {
      event.preventDefault()
      go(index + 1)
    }
  }

  return (
    <div className="carousel" aria-roledescription="carousel" aria-label={`${alt} images`}>
      <div className="carousel-stage" tabIndex={count > 1 ? 0 : undefined} onKeyDown={handleKeyDown}>
        <img src={imageUrl(images[index].url)} alt={`${alt}, image ${index + 1} of ${count}`} />
        {count > 1 && (
          <>
            <button type="button" className="carousel-nav prev" onClick={() => go(index - 1)} aria-label="Previous image">
              <Icon name="chevronLeft" size={20} />
            </button>
            <button type="button" className="carousel-nav next" onClick={() => go(index + 1)} aria-label="Next image">
              <Icon name="chevronRight" size={20} />
            </button>
            <span className="carousel-counter" aria-live="polite">{index + 1} / {count}</span>
          </>
        )}
      </div>

      {count > 1 && (
        <div className="carousel-thumbs">
          {images.map((image, thumbIndex) => (
            <button
              key={image.id}
              type="button"
              className="carousel-thumb"
              aria-current={thumbIndex === index}
              aria-label={`Show image ${thumbIndex + 1}`}
              onClick={() => setIndex(thumbIndex)}
            >
              <img src={imageUrl(image.url)} alt="" loading="lazy" />
            </button>
          ))}
        </div>
      )}
    </div>
  )
}

export default ImageCarousel
