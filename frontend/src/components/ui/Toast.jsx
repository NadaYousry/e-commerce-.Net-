import { createContext, useCallback, useContext, useMemo, useRef, useState } from 'react'
import Icon from './Icon'

const ToastContext = createContext(null)

const ICONS = { success: 'checkCircle', error: 'alert', info: 'alert' }

/** Usage: const toast = useToast(); toast.success('Saved.'); toast.error(error.message) */
export function ToastProvider({ children }) {
  const [toasts, setToasts] = useState([])
  const nextId = useRef(0)

  const dismiss = useCallback((id) => {
    setToasts((current) => current.filter((toast) => toast.id !== id))
  }, [])

  const show = useCallback((tone, message) => {
    const id = ++nextId.current
    setToasts((current) => [...current, { id, tone, message }].slice(-4))
    setTimeout(() => dismiss(id), tone === 'error' ? 6000 : 3500)
  }, [dismiss])

  const api = useMemo(() => ({
    success: (message) => show('success', message),
    error: (message) => show('error', message),
    info: (message) => show('info', message),
  }), [show])

  return (
    <ToastContext value={api}>
      {children}
      <div className="toast-region" aria-live="polite" aria-relevant="additions">
        {toasts.map((toast) => (
          <div key={toast.id} className={`toast toast-${toast.tone}`} role={toast.tone === 'error' ? 'alert' : 'status'}>
            <Icon name={ICONS[toast.tone]} size={18} />
            <span>{toast.message}</span>
            <button type="button" onClick={() => dismiss(toast.id)} aria-label="Dismiss notification">
              <Icon name="x" size={16} />
            </button>
          </div>
        ))}
      </div>
    </ToastContext>
  )
}

export function useToast() {
  return useContext(ToastContext)
}
