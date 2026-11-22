import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react'
import Icon from './Icon'

const ConfirmContext = createContext(null)

/**
 * Usage:
 *   const confirm = useConfirm()
 *   const done = await confirm({
 *     title: 'Delete product?',
 *     message: 'This can't be undone.',
 *     confirmLabel: 'Delete',
 *     tone: 'danger',
 *     action: () => apiRequest(...),   // optional; the dialog shows a spinner while it runs
 *   })
 * Resolves true when confirmed (and the action succeeded), false when cancelled.
 * If the action throws, the error is shown inside the dialog so the user can retry or cancel.
 */
export function ConfirmProvider({ children }) {
  const dialogRef = useRef(null)
  const cancelRef = useRef(null)
  const [request, setRequest] = useState(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => {
    const dialog = dialogRef.current
    if (request && !dialog.open) {
      dialog.showModal()
      // Focus the safe choice first, so pressing Enter by habit never deletes anything.
      cancelRef.current?.focus()
    } else if (!request && dialog.open) {
      dialog.close()
    }
  }, [request])

  const confirm = useCallback((options) => new Promise((resolve) => {
    setError('')
    setBusy(false)
    setRequest({ ...options, resolve })
  }), [])

  function finish(result) {
    request?.resolve(result)
    setRequest(null)
  }

  async function handleConfirm() {
    if (!request.action) {
      finish(true)
      return
    }

    setBusy(true)
    setError('')
    try {
      await request.action()
      finish(true)
    } catch (err) {
      setError(err?.message || 'Something went wrong. Please try again.')
    } finally {
      setBusy(false)
    }
  }

  const isDanger = request?.tone === 'danger'

  return (
    <ConfirmContext value={confirm}>
      {children}
      <dialog
        ref={dialogRef}
        className="dialog"
        aria-labelledby="confirm-title"
        aria-describedby="confirm-message"
        onCancel={(event) => {
          event.preventDefault()
          if (!busy) finish(false)
        }}
        onClick={(event) => {
          // A click on the backdrop lands on the <dialog> element itself.
          if (event.target === dialogRef.current && !busy) finish(false)
        }}
      >
        {request && (
          <>
            <div className="dialog-body">
              <div className={isDanger ? 'dialog-icon is-danger' : 'dialog-icon'}>
                <Icon name={request.icon ?? (isDanger ? 'alert' : 'checkCircle')} size={22} />
              </div>
              <h3 id="confirm-title">{request.title}</h3>
              <p id="confirm-message">{request.message}</p>
              {error && <div className="alert alert-error" role="alert"><Icon name="alert" size={18} /><div>{error}</div></div>}
            </div>
            <div className="dialog-actions">
              <button ref={cancelRef} type="button" className="btn btn-secondary" onClick={() => finish(false)} disabled={busy}>
                {request.cancelLabel ?? 'Cancel'}
              </button>
              <button type="button" className={isDanger ? 'btn btn-danger' : 'btn'} onClick={handleConfirm} disabled={busy}>
                {busy && <span className="spinner" aria-hidden="true" />}
                {busy ? (request.busyLabel ?? 'Working…') : (request.confirmLabel ?? 'Confirm')}
              </button>
            </div>
          </>
        )}
      </dialog>
    </ConfirmContext>
  )
}

export function useConfirm() {
  return useContext(ConfirmContext)
}
