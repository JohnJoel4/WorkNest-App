import { Icon } from './Icon'
import { useTheme } from './theme'

export function ThemeToggle({ className = 'icon-btn' }: { className?: string }) {
  const { theme, toggle } = useTheme()
  const dark = theme === 'dark'
  return (
    <button type="button" className={`${className} theme-toggle`} onClick={toggle} aria-pressed={dark} aria-label="Dark mode" title={dark ? 'Switch to light mode' : 'Switch to dark mode'}>
      <span className="theme-icon" key={theme}><Icon name={dark ? 'sun' : 'moon'} /></span>
    </button>
  )
}
