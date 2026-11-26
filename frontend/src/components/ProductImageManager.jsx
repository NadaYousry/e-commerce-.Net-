import { useRef, useState } from 'react'
import { apiRequest, imageUrl } from '../api'
import { useStore } from '../store'
import { ACCEPT_ATTRIBUTE, ALLOWED_TYPES_TEXT, MAX_SIZE_MB, checkFiles, uploadTemporary } from '../imageUpload'
import { useConfirm } from './ui/ConfirmDialog'
import { Alert } from './ui/Feedback'
import Icon from './ui/Icon'
import { useToast } from './ui/Toast'

const MAX_FILES = 5

/**
 * Upload / reorder-primary / delete product images.
 * The quick checks here only give instant feedback; the API re-validates every file
 * (extension, content type, size and the file's real signature) and generates the stored file name.
 */
function ProductImageManager({ productId, images, onChange }) {
  const { token } = useStore()
  const confirm = useConfirm()
  const toast = useToast()
  const inputRef = useRef(null)
  const [uploading, setUploading] = useState(false)
  const [busyImageId, setBusyImageId] = useState(null)
  const [error, setError] = useState('')
  const [dragging, setDragging] = useState(false)

  async function upload(fileList) {
    const files = Array.from(fileList)
    setError('')

    const problems = checkFiles(files)
    if (files.length > MAX_FILES) {
      problems.push(`Upload up to ${MAX_FILES} images at a time.`)
    }
    if (problems.length > 0) {
      setError(problems.join(' '))
      return
    }

    setUploading(true)
    try {
      // Same two steps as on the "New product" page: upload to temporary storage, then attach the ids.
      const uploads = await uploadTemporary(files, token)
      const updated = await apiRequest(`/api/admin/products/${productId}/images`, {
        method: 'POST',
        token,
        body: { images: uploads.map((upload) => ({ uploadId: upload.id })) },
      })
      onChange(updated)
      toast.success(`${files.length} ${files.length === 1 ? 'image' : 'images'} uploaded.`)
    } catch (err) {
      setError(Object.values(err.fieldErrors ?? {}).join(' ') || err.message)
    } finally {
      setUploading(false)
      if (inputRef.current) inputRef.current.value = ''
    }
  }

  async function setPrimary(image) {
    setBusyImageId(image.id)
    try {
      onChange(await apiRequest(`/api/admin/products/${productId}/images/${image.id}/primary`, { method: 'PUT', token }))
      toast.success('Main image updated.')
    } catch (err) {
      toast.error(err.message)
    } finally {
      setBusyImageId(null)
    }
  }

  async function remove(image) {
    let updated
    const removed = await confirm({
      title: 'Delete this image?',
      message: image.isPrimary && images.length > 1
        ? 'This is the main image. The next image will become the main image.'
        : 'The image will be permanently removed from this product.',
      confirmLabel: 'Delete image',
      busyLabel: 'Deleting…',
      tone: 'danger',
      icon: 'trash',
      action: async () => {
        updated = await apiRequest(`/api/admin/products/${productId}/images/${image.id}`, { method: 'DELETE', token })
      },
    })
    if (removed) {
      onChange(updated)
      toast.success('Image deleted.')
    }
  }

  return (
    <div className="image-manager">
      {images.length > 0 && (
        <div className="image-grid">
          {images.map((image, index) => (
            <div key={image.id} className={image.isPrimary ? 'image-tile is-primary' : 'image-tile'}>
              <img src={imageUrl(image.url)} alt={`Product image ${index + 1}`} />
              {image.isPrimary && <span className="badge badge-dark">Main</span>}
              <div className="image-tile-actions">
                {!image.isPrimary && (
                  <button type="button" className="btn btn-sm btn-icon" onClick={() => setPrimary(image)} disabled={busyImageId === image.id} aria-label={`Make image ${index + 1} the main image`} title="Make main image">
                    {busyImageId === image.id ? <span className="spinner" aria-hidden="true" /> : <Icon name="star" size={15} />}
                  </button>
                )}
                <button type="button" className="btn btn-sm btn-icon is-danger" onClick={() => remove(image)} aria-label={`Delete image ${index + 1}`} title="Delete image">
                  <Icon name="trash" size={15} />
                </button>
              </div>
            </div>
          ))}
        </div>
      )}

      <label
        className={dragging ? 'dropzone is-dragging' : 'dropzone'}
        onDragOver={(event) => {
          event.preventDefault()
          setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={(event) => {
          event.preventDefault()
          setDragging(false)
          if (!uploading) upload(event.dataTransfer.files)
        }}
      >
        <input
          ref={inputRef}
          type="file"
          multiple
          accept={ACCEPT_ATTRIBUTE}
          disabled={uploading}
          onChange={(event) => event.target.files.length && upload(event.target.files)}
        />
        {uploading ? <span className="spinner" aria-hidden="true" /> : <Icon name="upload" size={24} />}
        <strong>{uploading ? 'Uploading…' : 'Drop images here or click to browse'}</strong>
        <small>{ALLOWED_TYPES_TEXT} only · up to {MAX_SIZE_MB} MB each · {MAX_FILES} at a time</small>
      </label>

      {error && <Alert tone="error">{error}</Alert>}
    </div>
  )
}

export default ProductImageManager
