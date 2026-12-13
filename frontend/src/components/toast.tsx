import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { Icon } from './Icon'
import { ToastContext, type ToastTone as Tone } from './useToast'

interface ToastItem { id: number; message: string; tone: Tone }

/** Brief confirmation messages ("Saved") in a polite live region. */
export function ToastProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<ToastItem[]>([])
  const push = useCallback((message: string, tone: Tone = 'success') => {
    const id = Date.now() + Math.random()
    setItems((x) => [...x.slice(-2), { id, message, tone }])
    window.setTimeout(() => setItems((x) => x.filter((t) => t.id !== id)), 4000)
  }, [])
  const value = useMemo(() => push, [push])
  return (
    <ToastContext.Provider value={value}>
      {children}
      <div className="toasts" role="status" aria-live="polite">
        {items.map((t) => <div key={t.id} className={`toast ${t.tone}`}><Icon name={t.tone === 'success' ? 'check' : 'alert'} size={16} />{t.message}</div>)}
      </div>
    </ToastContext.Provider>
  )
}
