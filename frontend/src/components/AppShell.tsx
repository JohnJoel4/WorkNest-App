import { useEffect, useState, type ReactNode } from 'react'
import { Link, NavLink, useLocation, useNavigate } from 'react-router'
import { get } from '../api/client'
import { atLeast, type Workspace } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { ThemeToggle } from './ThemeToggle'
import { Icon, type IconName } from './Icon'
import { Avatar, Menu, type MenuItem } from './ui'

interface NavItem { to: string; label: string; icon: IconName; end?: boolean; admin?: boolean }

const WORK_NAV: NavItem[] = [
  { to: '.', label: 'Overview', icon: 'home', end: true },
  { to: 'inbox', label: 'Inbox', icon: 'inbox' },
  { to: 'projects', label: 'Projects', icon: 'folder' },
  { to: 'mine', label: 'My work', icon: 'check' },
  { to: 'work', label: 'All work', icon: 'list' },
]
const WORKSPACE_NAV: NavItem[] = [
  { to: 'members', label: 'Members', icon: 'users' },
  { to: 'teams', label: 'Teams', icon: 'team' },
  { to: 'billing', label: 'Billing', icon: 'card', admin: true },
  { to: 'settings', label: 'Settings', icon: 'settings', admin: true },
]

function SideLink({ item, unread }: { item: NavItem; unread: number }) {
  return (
    <NavLink to={item.to} end={item.end} className="side-link" title={item.label}>
      <Icon name={item.icon} />
      <span className="side-text">{item.label}</span>
      {item.to === 'inbox' && unread > 0 && <span className="count" aria-label={`${unread} unread`}>{unread}</span>}
    </NavLink>
  )
}

function WorkspaceSwitcher({ workspace }: { workspace: Workspace }) {
  const [others, setOthers] = useState<Workspace[]>([])
  const items: MenuItem[] = [
    ...(others.length ? others : [workspace]).map((w) => ({ label: w.name, to: `/w/${w.id}`, current: w.id === workspace.id, icon: 'folder' as const })),
    { sep: true, label: '-' },
    { label: 'All workspaces', to: '/', icon: 'list' },
    { label: 'Create a workspace', to: '/', icon: 'plus' },
  ]
  return (
    <Menu
      label="Switch workspace" align="left" block triggerClass="ws-switch"
      onOpen={() => { void get<Workspace[]>('/workspaces').then(setOthers).catch(() => undefined) }}
      trigger={<><Avatar name={workspace.name} size={30} /><span className="ws-meta"><strong>{workspace.name}</strong><span>{workspace.role}</span></span><Icon name="chevronDown" size={16} /></>}
      items={items}
    />
  )
}

/** Sidebar + header frame. Collapsible on desktop, icon rail on tablets, slide-in drawer on phones. */
export function AppShell({ workspace, unread = 0, children }: { workspace?: Workspace; unread?: number; children: ReactNode }) {
  const { user, logout } = useAuth()
  const nav = useNavigate()
  const location = useLocation()
  const [collapsed, setCollapsed] = useState(() => localStorage.getItem('wn.sidebar') === 'collapsed')
  const [drawer, setDrawer] = useState(false)
  const [drawerPath, setDrawerPath] = useState(location.pathname)
  if (drawerPath !== location.pathname) { setDrawerPath(location.pathname); setDrawer(false) }
  useEffect(() => localStorage.setItem('wn.sidebar', collapsed ? 'collapsed' : 'open'), [collapsed])
  const admin = workspace ? atLeast(workspace.role, 'Admin') : false
  const visible = (items: NavItem[]) => items.filter((i) => !i.admin || admin)

  const account: MenuItem[] = [
    { label: 'Your profile', to: '/profile', icon: 'user' },
    ...(import.meta.env.DEV ? [{ label: 'Dev mailbox', to: '/dev/mailbox', icon: 'mail' as const }] : []),
    { sep: true, label: '-' },
    { label: 'Sign out', icon: 'logout', onSelect: () => void logout().then(() => nav('/login')) },
  ]

  return (
    <div className={`shell${collapsed ? ' collapsed' : ''}${drawer ? ' drawer-open' : ''}`}>
      <aside className="sidebar">
        <Link to="/" className="brand" aria-label="WorkNest home">
          <span className="brand-mark" aria-hidden="true">W</span><span className="brand-text">WorkNest</span>
        </Link>
        {workspace ? (
          <>
            <WorkspaceSwitcher workspace={workspace} />
            <nav className="side-section" aria-label="Workspace">
              <span className="side-label">Work</span>
              {WORK_NAV.map((i) => <SideLink key={i.to} item={i} unread={unread} />)}
              <span className="side-label">Workspace</span>
              {visible(WORKSPACE_NAV).map((i) => <SideLink key={i.to} item={i} unread={unread} />)}
            </nav>
          </>
        ) : (
          <nav className="side-section" aria-label="Main">
            <NavLink to="/" end className="side-link" title="Workspaces"><Icon name="folder" /><span className="side-text">Workspaces</span></NavLink>
            <NavLink to="/profile" className="side-link" title="Profile"><Icon name="user" /><span className="side-text">Profile</span></NavLink>
          </nav>
        )}
        <div className="sidebar-foot">
          <button type="button" className="collapse-btn subtle" onClick={() => setCollapsed(!collapsed)} aria-pressed={collapsed} title={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}>
            <Icon name="sidebar" /><span className="side-text">{collapsed ? 'Expand' : 'Collapse'}</span>
          </button>
        </div>
      </aside>
      <div className="scrim" onClick={() => setDrawer(false)} aria-hidden="true" />
      <div className="main">
        <header className="topbar">
          <button type="button" className="icon-btn mobile-only" aria-label="Open navigation" aria-expanded={drawer} onClick={() => setDrawer(true)}><Icon name="menu" /></button>
          <div className="crumbs">
            {workspace ? <><span className="hide-mobile">Workspace</span><Icon name="chevronRight" size={14} /><strong>{workspace.name}</strong></> : <strong>WorkNest</strong>}
          </div>
          <span className="spacer" />
          {workspace && (
            <Link to={`/w/${workspace.id}/inbox`} className="icon-btn bell" aria-label={unread > 0 ? `Inbox, ${unread} unread` : 'Inbox'}>
              <Icon name="bell" />{unread > 0 && <span className="count" aria-hidden="true">{unread}</span>}
            </Link>
          )}
          <ThemeToggle />
          <Menu label="Account menu" triggerClass="account-btn" items={account} trigger={<><Avatar name={user?.displayName ?? '?'} size={30} /><span className="hide-mobile">{user?.displayName}</span><Icon name="chevronDown" size={16} /></>} />
        </header>
        <main className="content" id="content"><div className="page-anim" key={location.pathname}>{children}</div></main>
      </div>
    </div>
  )
}
