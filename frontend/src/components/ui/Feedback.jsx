import Icon from './Icon'

export function Spinner({ label = 'Loading' }) {
  return <span className="spinner" role="status" aria-label={label} />
}

export function PageLoader({ label = 'Loading…' }) {
  return (
    <div className="page-loader" role="status">
      <div className="row">
        <span className="spinner" aria-hidden="true" />
        <span>{label}</span>
      </div>
    </div>
  )
}

export function Skeleton({ width = '100%', height = 16, radius, style, className = '' }) {
  return <span className={`skeleton ${className}`} style={{ width, height, borderRadius: radius, ...style }} aria-hidden="true" />
}

export function EmptyState({ icon = 'box', title, children, action }) {
  return (
    <div className="empty-state">
      <div className="empty-state-icon"><Icon name={icon} size={26} /></div>
      <h3>{title}</h3>
      {children && <p>{children}</p>}
      {action}
    </div>
  )
}

const ALERT_ICONS = { error: 'alert', success: 'checkCircle', warning: 'alert', info: 'alert' }

export function Alert({ tone = 'info', children, role }) {
  return (
    <div className={`alert alert-${tone}`} role={role ?? (tone === 'error' ? 'alert' : 'status')}>
      <Icon name={ALERT_ICONS[tone]} size={18} />
      <div>{children}</div>
    </div>
  )
}

/** Full-page error with a retry button, for failed loads. */
export function ErrorState({ title = 'Something went wrong', message, onRetry }) {
  return (
    <div className="card">
      <EmptyState
        icon="alert"
        title={title}
        action={onRetry && (
          <button type="button" className="btn btn-secondary" onClick={onRetry}>
            <Icon name="refresh" size={16} /> Try again
          </button>
        )}
      >
        {message}
      </EmptyState>
    </div>
  )
}
