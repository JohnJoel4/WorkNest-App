import { useCallback, useSyncExternalStore } from 'react'

export type Theme = 'light' | 'dark'
const KEY = 'wn.theme'
const listeners = new Set<() => void>()

const read = (): Theme => {
  const attr = document.documentElement.getAttribute('data-theme')
  if (attr === 'dark' || attr === 'light') return attr
  return window.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'
}

/** Applies and persists the theme. A short-lived class lets colours cross-fade without animating every page load. */
export function setTheme(theme: Theme) {
  const root = document.documentElement
  root.classList.add('theme-anim')
  root.setAttribute('data-theme', theme)
  try { localStorage.setItem(KEY, theme) } catch { /* storage may be unavailable; the choice then lasts for this visit */ }
  window.setTimeout(() => root.classList.remove('theme-anim'), 300)
  listeners.forEach((l) => l())
}

export function useTheme() {
  const theme = useSyncExternalStore((cb) => { listeners.add(cb); return () => { listeners.delete(cb) } }, read)
  const toggle = useCallback(() => setTheme(read() === 'dark' ? 'light' : 'dark'), [])
  return { theme, toggle }
}
