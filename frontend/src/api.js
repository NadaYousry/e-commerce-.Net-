// Override with VITE_API_BASE (e.g. in frontend/.env.local) to point at another API instance.
export const API_BASE = import.meta.env.VITE_API_BASE ?? 'http://localhost:5249'

const priceFormatter = new Intl.NumberFormat('en-EG', { style: 'currency', currency: 'EGP' })

const dateFormatter = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeStyle: 'short' })

export function formatPrice(value) {
  return priceFormatter.format(value)
}

const shortDateFormatter = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' })

/** "22 Nov, 20:14": for narrow places such as the dashboard's recent orders. */
export function formatShortDate(value) {
  return shortDateFormatter.format(new Date(value))
}

export function formatDate(value) {
  return dateFormatter.format(new Date(value))
}

// Uploaded images come back as paths on the API ("/uploads/products/x.jpg"); external ones are full URLs.
export function imageUrl(url) {
  if (!url) {
    return ''
  }
  return url.startsWith('/') ? `${API_BASE}${url}` : url
}

// { search: 'lamp', onSale: true, minPrice: '' } -> "?search=lamp&onSale=true" (empty values are skipped)
export function toQueryString(params) {
  const query = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '' && value !== false) {
      query.set(key, String(value))
    }
  }
  const text = query.toString()
  return text ? `?${text}` : ''
}

// The store registers a handler here so that any 401 on an authenticated request
// (expired token, deactivated user, changed role) signs the user out in one place.
let unauthorizedHandler = null

export function onUnauthorized(handler) {
  unauthorizedHandler = handler
  return () => {
    if (unauthorizedHandler === handler) {
      unauthorizedHandler = null
    }
  }
}

export async function apiRequest(path, { token, body, ...options } = {}) {
  const headers = { ...options.headers }
  const isForm = body instanceof FormData

  // For FormData the browser sets the multipart Content-Type (with its boundary) itself.
  if (body !== undefined && !isForm) {
    headers['Content-Type'] = 'application/json'
  }

  if (token) {
    headers.Authorization = `Bearer ${token}`
  }

  const response = await fetch(`${API_BASE}${path}`, {
    ...options,
    // Sends and stores the API's cookies (the HttpOnly guest cart cookie) even though the API is on another port.
    credentials: 'include',
    headers,
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
  })

  const data = await response.json().catch(() => null)

  // Only for requests that sent a token: a wrong password on /login is also a 401 but isn't a lost session.
  if (response.status === 401 && token) {
    unauthorizedHandler?.()
  }

  if (!response.ok) {
    const error = new Error(
      (typeof data === 'string' && data) || data?.title || data?.message || `Request failed (${response.status}).`,
    )
    error.status = response.status
    error.fieldErrors = toFieldErrors(data?.errors)
    throw error
  }

  return data
}

// ASP.NET ProblemDetails keys look like "Email", "Address.FullName" or "$.paymentMethod";
// reduce them to the camelCase field name used by the forms.
function toFieldErrors(errors) {
  if (!errors || typeof errors !== 'object') {
    return {}
  }

  const result = {}
  for (const [key, messages] of Object.entries(errors)) {
    const last = key.replace(/^\$\.?/, '').split('.').pop().replace(/\[\d+\]$/, '')
    const name = last ? last.charAt(0).toLowerCase() + last.slice(1) : 'form'
    const message = Array.isArray(messages) ? messages.join(' ') : String(messages)
    result[name] = result[name] ? `${result[name]} ${message}` : message
  }
  return result
}

/** "-15%" or "-EGP 300.00" style offer label for a discounted product. */
export function discountLabel(product) {
  if (product.discountPercent) {
    return `-${Number(product.discountPercent)}%`
  }
  if (product.discountAmount) {
    return `-${formatPrice(product.discountAmount)}`
  }
  return 'Sale'
}
