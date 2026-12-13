import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { Icon, type IconName } from './Icon'

export function Field({ label, error, hint, children }: { label: string; error?: string; hint?: string; children: ReactNode }) {
  return (
    <label className="field">
      <span className="field-label">{label}</span>
      {children}
      {hint && !error && <small className="hint">{hint}</small>}
      {error && <small className="error" role="alert">{error}</small>}
    </label>
  )
}

/** Inline alert. Errors announce themselves; a 402 plan-limit error links to the plans page. */
export function ErrorNote({ error }: { error: unknown }) {
  const { workspaceId } = useParams()
  if (!error) return null
  const msg = error instanceof ApiError ? error.message : 'Something went wrong. Please try again.'
  return (
    <p className="banner error" role="alert">
      <Icon name="alert" size={16} />
      <span>
        {msg}
        {error instanceof ApiError && error.status === 402 && workspaceId && <> <Link to={`/w/${workspaceId}/billing`}>View plans</Link></>}
      </span>
    </p>
  )
}

export function Notice({ tone = 'info', children }: { tone?: 'info' | 'success' | 'warning'; children: ReactNode }) {
  return (
    <p className={`banner ${tone}`} role="status">
      <Icon name={tone === 'success' ? 'check' : tone === 'warning' ? 'alert' : 'info'} size={16} />
      <span>{children}</span>
    </p>
  )
}

export function Card({ title, description, children, actions, flush }: { title?: string; description?: string; children: ReactNode; actions?: ReactNode; flush?: boolean }) {
  return (
    <section className={`card${flush ? ' flush' : ''}`}>
      {(title || actions) && (
        <header className="card-head">
          <div>
            {title && <h2>{title}</h2>}
            {description && <p className="muted">{description}</p>}
          </div>
          {actions && <div className="card-actions">{actions}</div>}
        </header>
      )}
      {children}
    </section>
  )
}

export function PageHeader({ title, description, actions, badge }: { title: string; description?: string; actions?: ReactNode; badge?: ReactNode }) {
  return (
    <div className="page-header">
      <div>
        <h1>{title} {badge}</h1>
        {description && <p className="muted">{description}</p>}
      </div>
      {actions && <div className="page-actions">{actions}</div>}
    </div>
  )
}

export function EmptyState({ icon = 'spark', title, children, action }: { icon?: IconName; title: string; children?: ReactNode; action?: ReactNode }) {
  return (
    <div className="empty">
      <span className="empty-icon"><Icon name={icon} size={22} /></span>
      <p className="empty-title">{title}</p>
      {children && <p className="muted">{children}</p>}
      {action}
    </div>
  )
}

export function Loading({ label = 'Loading…' }: { label?: string }) {
  return (
    <div className="loading" role="status">
      <span className="sr-only">{label}</span>
      <div className="skeleton-stack" aria-hidden="true"><span className="skeleton" style={{ width: '38%', height: '1.6rem' }} /><span className="skeleton" style={{ width: '62%' }} /><span className="skeleton" style={{ width: '100%', height: '5rem' }} /><span className="skeleton" style={{ width: '100%', height: '5rem' }} /></div>
    </div>
  )
}

export function Avatar({ name, size = 28 }: { name: string; size?: number }) {
  const initials = name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('') || '?'
  let hue = 0
  for (const ch of name) hue = (hue * 31 + ch.charCodeAt(0)) % 360
  return <span className="avatar" aria-hidden="true" style={{ width: size, height: size, fontSize: size * 0.4, background: `hsl(${hue} 45% 92%)`, color: `hsl(${hue} 55% 28%)` }}>{initials}</span>
}

/** Short help text on hover or keyboard focus. */
export function Hint({ text, children }: { text: string; children?: ReactNode }) {
  const id = useId()
  return (
    <span className="hint-wrap">
      <span tabIndex={0} className="hint-trigger" aria-describedby={id}>{children ?? <Icon name="info" size={15} />}</span>
      <span role="tooltip" id={id} className="hint-bubble">{text}</span>
    </span>
  )
}

function useDismiss(open: boolean, close: () => void, ref: React.RefObject<HTMLElement | null>) {
  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') close() }
    const onClick = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) close() }
    document.addEventListener('keydown', onKey)
    document.addEventListener('mousedown', onClick)
    return () => { document.removeEventListener('keydown', onKey); document.removeEventListener('mousedown', onClick) }
  }, [open, close, ref])
}

export interface MenuItem { sep?: boolean; label: string; onSelect?: () => void; to?: string; danger?: boolean; icon?: IconName; current?: boolean }

/** Dropdown of actions (or links). Keyboard: Enter or Down opens, arrows move, Escape closes. */
export function Menu({ label, trigger, items, align = 'right', onOpen, triggerClass = 'menu-trigger', block }: { label: string; trigger: ReactNode; items: MenuItem[]; align?: 'left' | 'right'; onOpen?: () => void; triggerClass?: string; block?: boolean }) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  const close = () => setOpen(false)
  useDismiss(open, close, ref)
  useEffect(() => { if (open) ref.current?.querySelector<HTMLElement>('[role=menuitem]')?.focus() }, [open])
  const move = (e: React.KeyboardEvent) => {
    const els = [...(ref.current?.querySelectorAll<HTMLElement>('[role=menuitem]') ?? [])]
    const i = els.indexOf(document.activeElement as HTMLElement)
    if (e.key === 'ArrowDown') { e.preventDefault(); els[(i + 1) % els.length]?.focus() }
    if (e.key === 'ArrowUp') { e.preventDefault(); els[(i - 1 + els.length) % els.length]?.focus() }
  }
  return (
    <div className={`menu${block ? ' block' : ''}`} ref={ref}>
      <button type="button" className={triggerClass} aria-haspopup="menu" aria-expanded={open} aria-label={label} onClick={() => { if (!open) onOpen?.(); setOpen(!open) }}>
        {trigger}
      </button>
      {open && (
        <div className={`menu-list ${align}`} role="menu" aria-label={label} onKeyDown={move}>
          {items.map((it) =>
            it.sep ? <div key={it.label} className="menu-sep" role="separator" /> : it.to ? (
              <Link key={it.label} role="menuitem" to={it.to} className={`menu-item${it.current ? ' current' : ''}`} onClick={close}>
                {it.icon && <Icon name={it.icon} size={16} />}{it.label}
              </Link>
            ) : (
              <button key={it.label} type="button" role="menuitem" className={`menu-item${it.danger ? ' danger' : ''}`} onClick={() => { close(); it.onSelect?.() }}>
                {it.icon && <Icon name={it.icon} size={16} />}{it.label}
              </button>
            ),
          )}
        </div>
      )}
    </div>
  )
}

/** Accessible modal: traps Tab, closes on Escape or backdrop click, restores focus. */
export function Modal({ title, children, onClose, footer }: { title: string; children: ReactNode; onClose: () => void; footer?: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null)
  const titleId = useId()
  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null
    const focusables = () => [...(ref.current?.querySelectorAll<HTMLElement>('button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])') ?? [])].filter((el) => !el.hasAttribute('disabled'))
    ;(focusables().find((el) => el.dataset.autofocus !== undefined) ?? focusables()[0])?.focus()
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') { e.stopPropagation(); onClose() }
      if (e.key === 'Tab') {
        const els = focusables()
        if (els.length === 0) return
        const first = els[0]!, last = els[els.length - 1]!
        if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus() }
        else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus() }
      }
    }
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('keydown', onKey); previous?.focus() }
  }, [onClose])
  return (
    <div className="modal-backdrop" onMouseDown={(e) => { if (e.target === e.currentTarget) onClose() }}>
      <div className="modal" role="dialog" aria-modal="true" aria-labelledby={titleId} ref={ref}>
        <header className="modal-head">
          <h2 id={titleId}>{title}</h2>
          <button type="button" className="icon-btn" aria-label="Close dialog" onClick={onClose}><Icon name="close" /></button>
        </header>
        <div className="modal-body">{children}</div>
        {footer && <footer className="modal-foot">{footer}</footer>}
      </div>
    </div>
  )
}

export function ConfirmDialog({ title, message, confirmLabel, danger = true, onConfirm, onCancel }: { title: string; message: ReactNode; confirmLabel: string; danger?: boolean; onConfirm: () => void; onCancel: () => void }) {
  return (
    <Modal
      title={title}
      onClose={onCancel}
      footer={<><button type="button" onClick={onCancel} data-autofocus>Cancel</button><button type="button" className={danger ? 'danger solid' : 'primary'} onClick={onConfirm}>{confirmLabel}</button></>}
    >
      <p>{message}</p>
    </Modal>
  )
}

export function Segmented<T extends string>({ label, value, options, onChange }: { label: string; value: T; options: { value: T; label: string; icon?: IconName }[]; onChange: (v: T) => void }) {
  return (
    <div className="segmented" role="group" aria-label={label}>
      {options.map((o) => (
        <button key={o.value} type="button" aria-pressed={value === o.value} onClick={() => onChange(o.value)}>
          {o.icon && <Icon name={o.icon} size={15} />}{o.label}
        </button>
      ))}
    </div>
  )
}

export function Tabs<T extends string>({ label, value, options, onChange }: { label: string; value: T; options: { value: T; label: string }[]; onChange: (v: T) => void }) {
  return (
    <div className="tablist" role="tablist" aria-label={label}>
      {options.map((o) => (
        <button key={o.value} type="button" role="tab" aria-selected={value === o.value} onClick={() => onChange(o.value)}>{o.label}</button>
      ))}
    </div>
  )
}
