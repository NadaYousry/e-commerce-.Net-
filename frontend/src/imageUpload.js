import { apiRequest } from './api'

// Shared by the "New product" uploader and the edit page's image manager.

export const ACCEPTED_TYPES = ['image/jpeg', 'image/png', 'image/webp']
export const MAX_SIZE_MB = 5
export const MAX_IMAGES_PER_PRODUCT = 10
const FILES_PER_REQUEST = 5

// Quick checks for instant feedback only. The API re-validates every file, including its real signature.
export function checkFiles(files) {
  return files
    .filter((file) => !ACCEPTED_TYPES.includes(file.type) || file.size > MAX_SIZE_MB * 1024 * 1024)
    .map((file) => `“${file.name}” must be a JPG, PNG or WebP image up to ${MAX_SIZE_MB} MB.`)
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
