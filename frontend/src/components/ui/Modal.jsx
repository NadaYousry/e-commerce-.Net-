import { useEffect, useRef } from 'react'
import Icon from './Icon'

/** A native <dialog> for forms (focus trap, Esc to close and backdrop come from the browser). */
function Modal({ open, onClose, title, children, busy = false }) {
  const dialogRef = useRef(null)

  useEffect(() => {
    const dialog = dialogRef.current
    if (open && !dialog.open) {
      dialog.showModal()
    } else if (!open && dialog.open) {
      dialog.close()
    }
  }, [open])

  return (
    <dialog
      ref={dialogRef}
      className="dialog dialog-wide"
      aria-labelledby="modal-title"
      onCancel={(event) => {
        event.preventDefault()
        if (!busy) onClose()
      }}
    >
      {open && (
        <>
          <div className="dialog-body">
            <div className="row-between">
              <h3 id="modal-title">{title}</h3>
              <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={onClose} disabled={busy} aria-label="Close">
                <Icon name="x" size={18} />
              </button>
            </div>
          </div>
          {children}
        </>
      )}
    </dialog>
  )
}

export default Modal
