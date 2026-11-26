import { apiRequest } from './api'

// Shared by the "New product" uploader and the edit page's image manager.

// Only JPG and PNG images are allowed (the API enforces the same list).
export const ACCEPTED_TYPES = ['image/jpeg', 'image/png']
const ACCEPTED_EXTENSIONS = ['.jpg', '.jpeg', '.png']
// For the file picker's `accept`: types plus extensions, so the dialog filters reliably on every OS.
export const ACCEPT_ATTRIBUTE = [...ACCEPTED_TYPES, ...ACCEPTED_EXTENSIONS].join(',')
export const ALLOWED_TYPES_TEXT = 'JPG or PNG'
export const MAX_SIZE_MB = 5
export const MAX_IMAGES_PER_PRODUCT = 10
const FILES_PER_REQUEST = 5

function hasAllowedType(file) {
  const name = file.name.toLowerCase()
  return ACCEPTED_TYPES.includes(file.type) && ACCEPTED_EXTENSIONS.some((extension) => name.endsWith(extension))
}

// Quick checks for instant feedback only. The API re-validates every file, including its real signature.
export function checkFiles(files) {
  return files.flatMap((file) => {
    if (!hasAllowedType(file)) {
      return [`“${file.name}” isn’t allowed. Only ${ALLOWED_TYPES_TEXT} images can be uploaded.`]
    }
    if (file.size > MAX_SIZE_MB * 1024 * 1024) {
      return [`“${file.name}” is larger than ${MAX_SIZE_MB} MB.`]
    }
    return []
  })
}

/** Uploads files to the temporary upload API in batches. Resolves to the server's upload records, in order. */
export async function uploadTemporary(files, token) {
  const results = []
  for (let start = 0; start < files.length; start += FILES_PER_REQUEST) {
    const form = new FormData()
    files.slice(start, start + FILES_PER_REQUEST).forEach((file) => form.append('files', file))
    results.push(...await apiRequest('/api/admin/uploads/images', { method: 'POST', token, body: form }))
  }
  return results
}
