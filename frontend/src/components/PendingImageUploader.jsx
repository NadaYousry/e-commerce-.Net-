import { useEffect, useRef, useState } from 'react'
import { apiRequest } from '../api'
import { ACCEPT_ATTRIBUTE, ALLOWED_TYPES_TEXT, MAX_IMAGES_PER_PRODUCT as MAX_IMAGES, MAX_SIZE_MB, checkFiles, uploadTemporary } from '../imageUpload'
import { useStore } from '../store'
import { Alert } from './ui/Feedback'
import Icon from './ui/Icon'

let nextKey = 0

/**
 * Images for a product that doesn't exist yet ("New product" page).
 * Each file is uploaded to the API's temporary storage right away and previewed from the browser's own copy
 * (URL.createObjectURL), so temporary files never need a public URL. The parent sends the upload ids with
 * "Create product". `items` is controlled by the parent: [{ key, previewUrl, fileName, uploadId, status, error }].
 */
function PendingImageUploader({ items, onChange, primaryKey, onPrimaryChange }) {
  const { token } = useStore()
  const inputRef = useRef(null)
  const replaceRef = useRef(null)
  const [replacingKey, setReplacingKey] = useState(null)
  const [error, setError] = useState('')
  const [dragging, setDragging] = useState(false)
  // Always the latest items, for updates that finish after an upload (the props may have changed meanwhile).
  const itemsRef = useRef(items)
  useEffect(() => {
    itemsRef.current = items
  }, [items])

  // Free the browser's preview copies when leaving the page.
  useEffect(() => () => itemsRef.current.forEach((item) => URL.revokeObjectURL(item.previewUrl)), [])

  function update(transform) {
    const next = transform(itemsRef.current)
    itemsRef.current = next
    onChange(next)
  }

  async function startUploads(newItems, files) {
    try {
      const uploaded = await uploadTemporary(files, token)
      update((current) => current.map((item) => {
        const index = newItems.findIndex((candidate) => candidate.key === item.key)
        return index === -1 ? item : { ...item, uploadId: uploaded[index].id, status: 'ready' }
      }))
    } catch (err) {
      const message = Object.values(err.fieldErrors ?? {}).join(' ') || err.message
      update((current) => current.map((item) => (newItems.some((candidate) => candidate.key === item.key) ? { ...item, status: 'error', error: message } : item)))
      setError(message)
    }
  }

  function addFiles(fileList) {
    const files = Array.from(fileList)
    setError('')
    const problems = checkFiles(files)
    if (items.length + files.length > MAX_IMAGES) {
      problems.push(`A product can have at most ${MAX_IMAGES} images.`)
    }
    if (problems.length > 0) {
      setError(problems.join(' '))
      return
    }

    const newItems = files.map((file) => ({
      key: `pending-${++nextKey}`,
      previewUrl: URL.createObjectURL(file),
      fileName: file.name,
      uploadId: null,
      status: 'uploading',
    }))
    update((current) => [...current, ...newItems])
    if (!primaryKey) {
      onPrimaryChange(newItems[0].key)
    }
    startUploads(newItems, files)
  }

  function remove(item) {
    URL.revokeObjectURL(item.previewUrl)
    const remaining = itemsRef.current.filter((candidate) => candidate.key !== item.key)
    update(() => remaining)
    if (primaryKey === item.key) {
      onPrimaryChange(remaining[0]?.key ?? null)
    }
    // Tell the server it can drop the file now (it would also expire on its own).
    if (item.uploadId) {
      apiRequest(`/api/admin/uploads/images/${item.uploadId}`, { method: 'DELETE', token }).catch(() => {})
    }
  }

  async function replace(item, file) {
    setError('')
    const problems = checkFiles([file])
    if (problems.length > 0) {
      setError(problems.join(' '))
      return
    }
    const replacement = { key: `pending-${++nextKey}`, previewUrl: URL.createObjectURL(file), fileName: file.name, uploadId: null, status: 'uploading' }
    update((current) => current.map((candidate) => (candidate.key === item.key ? replacement : candidate)))
    if (primaryKey === item.key) {
      onPrimaryChange(replacement.key)
    }
    URL.revokeObjectURL(item.previewUrl)
    if (item.uploadId) {
      apiRequest(`/api/admin/uploads/images/${item.uploadId}`, { method: 'DELETE', token }).catch(() => {})
    }
    await startUploads([replacement], [file])
  }

  return (
    <div className="image-manager">
      {items.length > 0 && (
        <div className="image-grid">
          {items.map((item, index) => {
            const isPrimary = item.key === primaryKey
            return (
              <div key={item.key} className={`image-tile${isPrimary ? ' is-primary' : ''}${item.status === 'error' ? ' has-error' : ''}`}>
                <img src={item.previewUrl} alt={`New image ${index + 1}: ${item.fileName}`} />
                {isPrimary && <span className="badge badge-dark">Main</span>}
                {item.status === 'uploading' && <span className="image-tile-status"><span className="spinner" aria-hidden="true" /> Uploading</span>}
                {item.status === 'error' && <span className="image-tile-status is-error"><Icon name="alert" size={14} /> Failed</span>}
                <div className="image-tile-actions">
                  {!isPrimary && item.status !== 'error' && (
                    <button type="button" className="btn btn-sm btn-icon" onClick={() => onPrimaryChange(item.key)} aria-label={`Make image ${index + 1} the main image`} title="Make main image">
                      <Icon name="star" size={15} />
                    </button>
                  )}
                  <button type="button" className="btn btn-sm btn-icon" disabled={item.status === 'uploading'}
                    onClick={() => { setReplacingKey(item.key); replaceRef.current?.click() }} aria-label={`Replace image ${index + 1}`} title="Replace image">
                    <Icon name="refresh" size={15} />
                  </button>
                  <button type="button" className="btn btn-sm btn-icon is-danger" onClick={() => remove(item)} aria-label={`Remove image ${index + 1}`} title="Remove image">
                    <Icon name="trash" size={15} />
                  </button>
                </div>
              </div>
            )
          })}
        </div>
      )}

      <input
        ref={replaceRef}
        type="file"
        hidden
        accept={ACCEPT_ATTRIBUTE}
        onChange={(event) => {
          const file = event.target.files[0]
          const item = items.find((candidate) => candidate.key === replacingKey)
          event.target.value = ''
          if (file && item) replace(item, file)
        }}
      />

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
          addFiles(event.dataTransfer.files)
        }}
      >
        <input
          ref={inputRef}
          type="file"
          multiple
          accept={ACCEPT_ATTRIBUTE}
          onChange={(event) => {
            if (event.target.files.length) addFiles(event.target.files)
            event.target.value = ''
          }}
        />
        <Icon name="upload" size={24} />
        <strong>Drop images here or click to browse</strong>
        <small>{ALLOWED_TYPES_TEXT} only · up to {MAX_SIZE_MB} MB each · up to {MAX_IMAGES} images</small>
      </label>

      {error && <Alert tone="error">{error}</Alert>}
    </div>
  )
}

export default PendingImageUploader
