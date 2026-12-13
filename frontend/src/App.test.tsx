import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AppRoutes } from './App'
import { AuthProvider } from './auth/AuthContext'
import { resetCsrf } from './api/client'

type Handler = (init: RequestInit | undefined) => { status?: number; body?: unknown }
let routes: Record<string, Handler>
const calls: { key: string; init?: RequestInit }[] = []

beforeEach(() => {
  resetCsrf()
  calls.length = 0
  routes = { 'GET /api/v1/auth/csrf': () => ({ body: { token: 'csrf-1' } }) }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const key = `${init?.method ?? 'GET'} ${url}`
    calls.push({ key, init })
    const handler = routes[key]
    if (!handler) throw new Error(`Unexpected request ${key}`)
    const { status = 200, body } = handler(init)
    return new Response(body === undefined ? null : JSON.stringify(body), { status })
  }))
})
afterEach(() => vi.unstubAllGlobals())

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </MemoryRouter>,
  )
}

const me = { id: 'u1', email: 'ada@example.test', displayName: 'Ada', jobTitle: null }

describe('routing and auth', () => {
  it('sends anonymous visitors to the sign-in page', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ status: 401 })
    renderAt('/')
    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('signs in with the CSRF header and then shows the workspaces', async () => {
    let signedIn = false
    routes['GET /api/v1/auth/me'] = () => (signedIn ? { body: me } : { status: 401 })
    routes['POST /api/v1/auth/login'] = () => { signedIn = true; return { body: me } }
    routes['GET /api/v1/workspaces'] = () => ({ body: [{ id: 'w1', name: 'Acme', slug: 'acme', role: 'Owner', createdAt: '2026-01-01T00:00:00Z' }] })
    renderAt('/login')
    await userEvent.type(await screen.findByLabelText('Email'), 'ada@example.test')
    await userEvent.type(screen.getByLabelText('Password'), 'Correct-Horse-Battery-1')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('link', { name: /^Acme/ })).toBeInTheDocument()
    const login = calls.find((c) => c.key === 'POST /api/v1/auth/login')!
    expect((login.init!.headers as Record<string, string>)['X-XSRF-TOKEN']).toBe('csrf-1')
    expect(login.init!.credentials).toBe('include')
  })

  it('shows a generic error for bad credentials', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ status: 401 })
    routes['POST /api/v1/auth/login'] = () => ({ status: 401, body: { title: 'Invalid email or password.', code: 'invalid_credentials' } })
    renderAt('/login')
    await userEvent.type(await screen.findByLabelText('Email'), 'ada@example.test')
    await userEvent.type(screen.getByLabelText('Password'), 'wrong')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.')
  })

  it('offers to resend the confirmation email for unconfirmed accounts', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ status: 401 })
    routes['POST /api/v1/auth/login'] = () => ({ status: 403, body: { title: 'Confirm your email address before signing in.', code: 'email_not_confirmed' } })
    routes['POST /api/v1/auth/resend-confirmation'] = () => ({ status: 202 })
    renderAt('/login')
    await userEvent.type(await screen.findByLabelText('Email'), 'ada@example.test')
    await userEvent.type(screen.getByLabelText('Password'), 'Correct-Horse-Battery-1')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Resend confirmation email' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Confirmation email sent' })).toBeDisabled())
  })

  it('shows field errors from the server on registration', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ status: 401 })
    routes['POST /api/v1/auth/register'] = () => ({ status: 400, body: { title: 'Invalid', code: 'validation_failed', errors: { password: ['Passwords must have at least one digit.'] } } })
    renderAt('/register')
    await userEvent.type(await screen.findByLabelText('Your name'), 'Ada')
    await userEvent.type(screen.getByLabelText('Work email'), 'ada@example.test')
    await userEvent.type(screen.getByLabelText(/Password/), 'NoDigitsHereAtAll')
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))
    expect(await screen.findByText('Passwords must have at least one digit.')).toBeInTheDocument()
  })
})

describe('workspace members', () => {
  const ws = { id: 'w1', name: 'Acme', slug: 'acme', role: 'Admin', createdAt: '2026-01-01T00:00:00Z' }
  const members = [
    { userId: 'u1', email: 'ada@example.test', displayName: 'Ada', role: 'Admin', joinedAt: '2026-01-01T00:00:00Z' },
    { userId: 'u2', email: 'bob@example.test', displayName: 'Bob', role: 'Member', joinedAt: '2026-01-01T00:00:00Z' },
    { userId: 'u3', email: 'cy@example.test', displayName: 'Cy', role: 'Owner', joinedAt: '2026-01-01T00:00:00Z' },
  ]

  it('lets admins manage members below admin only', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: ws })
    routes['GET /api/v1/workspaces/w1/members'] = () => ({ body: members })
    routes['GET /api/v1/workspaces/w1/invitations'] = () => ({ body: [] })
    renderAt('/w/w1/members')
    expect(await screen.findByLabelText('Role for Bob')).toBeInTheDocument()
    expect(screen.queryByLabelText('Role for Cy')).not.toBeInTheDocument() // owner
    expect(screen.queryByLabelText('Role for Ada')).not.toBeInTheDocument() // self
    expect(screen.getAllByRole('button', { name: 'Remove' })).toHaveLength(1)
    // Admins cannot grant Admin or Owner.
    const options = within(screen.getByLabelText('Role for Bob')).getAllByRole('option').map((o) => o.textContent)
    expect(options).toEqual(['Guest', 'Member'])
  })

  it('hides invitations and settings from plain members', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: { ...ws, role: 'Member' } })
    routes['GET /api/v1/workspaces/w1/members'] = () => ({ body: members })
    renderAt('/w/w1/members')
    await screen.findByText('Bob')
    expect(screen.queryByText('Invite people')).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Settings' })).not.toBeInTheDocument()
  })
})

describe('work management', () => {
  const ws = { id: 'w1', name: 'Acme', slug: 'acme', role: 'Member', createdAt: '2026-01-01T00:00:00Z' }
  const item = (over: Record<string, unknown>) => ({
    id: 'i1', projectId: 'p1', projectKey: 'WN', number: 1, key: 'WN-1', type: 'Task', title: 'Write docs', status: 'Todo', priority: 'High',
    assigneeId: null, assigneeName: null, reporterId: 'u1', parentId: null, dueDate: null, subtaskCount: 0, subtasksDone: 0,
    createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z', ...over,
  })
  const project = { id: 'p1', key: 'WN', name: 'Website', description: null, status: 'Active', openItems: 1, totalItems: 1, createdAt: '2026-01-01T00:00:00Z' }

  function seed(role = 'Member', status = 'Active') {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: { ...ws, role } })
    routes['GET /api/v1/workspaces/w1/members'] = () => ({ body: [] })
    routes['GET /api/v1/workspaces/w1/projects/p1'] = () => ({ body: { ...project, status } })
  }

  it('lists items with filters sent to the API and lets members add items', async () => {
    seed()
    const seen: string[] = []
    routes['GET /api/v1/workspaces/w1/projects/p1/items?sort=created&dir=desc&page=1'] = () => { seen.push('all'); return { body: { items: [item({})], total: 1, page: 1, pageSize: 25 } } }
    routes['GET /api/v1/workspaces/w1/projects/p1/items?status=Done&sort=created&dir=desc&page=1'] = () => { seen.push('done'); return { body: { items: [], total: 0, page: 1, pageSize: 25 } } }
    routes['POST /api/v1/workspaces/w1/projects/p1/items'] = () => ({ status: 201, body: item({}) })
    renderAt('/w/w1/projects/p1')
    expect(await screen.findByRole('link', { name: 'WN-1' })).toBeInTheDocument()
    await userEvent.selectOptions(screen.getByLabelText('Status filter'), 'Done')
    expect(await screen.findByText('No work items match.')).toBeInTheDocument()
    expect(seen).toEqual(['all', 'done'])

    await userEvent.type(screen.getByLabelText('New work item'), 'Ship it')
    await userEvent.click(screen.getByRole('button', { name: 'Add' }))
    await waitFor(() => expect(calls.some((c) => c.key === 'POST /api/v1/workspaces/w1/projects/p1/items')).toBe(true))
    const body = JSON.parse(calls.find((c) => c.key.startsWith('POST /api/v1/workspaces/w1/projects/p1/items'))!.init!.body as string)
    expect(body).toMatchObject({ title: 'Ship it', type: 'Task', priority: 'Medium', assigneeId: null })
  })

  it('hides creation controls for guests and archived projects', async () => {
    seed('Guest')
    routes['GET /api/v1/workspaces/w1/projects/p1/items?sort=created&dir=desc&page=1'] = () => ({ body: { items: [item({})], total: 1, page: 1, pageSize: 25 } })
    renderAt('/w/w1/projects/p1')
    await screen.findByRole('link', { name: 'WN-1' })
    expect(screen.queryByLabelText('New work item')).not.toBeInTheDocument()
  })

  it('shows archived projects as read-only', async () => {
    seed('Admin', 'Archived')
    routes['GET /api/v1/workspaces/w1/projects/p1/items?sort=created&dir=desc&page=1'] = () => ({ body: { items: [], total: 0, page: 1, pageSize: 25 } })
    renderAt('/w/w1/projects/p1')
    expect(await screen.findByText('This project is archived and read-only.')).toBeInTheDocument()
    expect(screen.queryByLabelText('New work item')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Unarchive' })).toBeInTheDocument()
  })

  it('updates the status of an item from its detail page', async () => {
    seed()
    const detail = { item: item({}), description: 'Details', reporterName: 'Ada', parent: null, subtasks: [] }
    routes['GET /api/v1/workspaces/w1/items/i1'] = () => ({ body: detail })
    routes['GET /api/v1/workspaces/w1/items/i1/comments'] = () => ({ body: [{ id: 'c1', workItemId: 'i1', authorId: 'u1', authorName: 'Ada', body: 'Looks good', createdAt: '2026-01-01T00:00:00Z', editedAt: null }] })
    routes['GET /api/v1/workspaces/w1/items/i1/activity'] = () => ({ body: [{ id: 'a1', workItemId: 'i1', itemKey: 'WN-1', actorId: 'u1', actorName: 'Ada', kind: 'status_changed', detail: 'Todo → Done', createdAt: '2026-01-01T00:00:00Z' }] })
    routes['PATCH /api/v1/workspaces/w1/items/i1'] = () => ({ body: item({ status: 'Done' }) })
    renderAt('/w/w1/items/i1')
    expect(await screen.findByText('Looks good')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: 'Activity' }))
    expect(await screen.findByText(/changed status: Todo → Done/)).toBeInTheDocument()
    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Done')
    await waitFor(() => expect(calls.some((c) => c.key === 'PATCH /api/v1/workspaces/w1/items/i1')).toBe(true))
    expect(JSON.parse(calls.find((c) => c.key.startsWith('PATCH'))!.init!.body as string)).toEqual({ status: 'Done' })
  })
})

describe('insights', () => {
  const ws = { id: 'w1', name: 'Acme', slug: 'acme', role: 'Member', createdAt: '2026-01-01T00:00:00Z' }
  const dash = {
    open: 7, done: 3, overdue: 2, dueSoon: 1, unassigned: 4, completedLast7Days: 2,
    byStatus: [{ name: 'Todo', count: 5 }, { name: 'InProgress', count: 2 }, { name: 'InReview', count: 0 }, { name: 'Done', count: 3 }],
    openByPriority: [{ name: 'Urgent', count: 1 }], openByType: [{ name: 'Bug', count: 1 }],
    workload: [{ userId: null, name: 'Unassigned', open: 4 }], trend: [{ date: '2026-12-13', created: 3, completed: 1 }],
    overdueItems: [{ id: 'i1', key: 'WN-1', title: 'Late thing', dueDate: '2026-12-01', assigneeName: null }],
  }

  it('shows dashboard figures and the unread badge', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: ws })
    routes['GET /api/v1/workspaces/w1/projects'] = () => ({ body: [] })
    routes['GET /api/v1/workspaces/w1/dashboard'] = () => ({ body: dash })
    routes['GET /api/v1/workspaces/w1/notifications?unread=true'] = () => ({ body: { items: [], unread: 3 } })
    renderAt('/w/w1')
    expect(await screen.findByText('Late thing')).toBeInTheDocument()
    expect(screen.getAllByText('Overdue').length).toBeGreaterThan(0)
    expect(await screen.findByLabelText('3 unread')).toBeInTheDocument()
  })

  it('marks all notifications as read', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: ws })
    routes['GET /api/v1/workspaces/w1/notifications?unread=true'] = () => ({ body: { items: [], unread: 1 } })
    let read = false
    routes['GET /api/v1/workspaces/w1/notifications'] = () => ({ body: { unread: read ? 0 : 1, items: [{ id: 'n1', kind: 'assigned', message: 'WN-1 was assigned to you: Fix it', workItemId: 'i1', itemKey: 'WN-1', actorName: 'Bob', createdAt: '2026-01-01T00:00:00Z', readAt: read ? '2026-01-02T00:00:00Z' : null }] } })
    routes['POST /api/v1/workspaces/w1/notifications/read-all'] = () => { read = true; return { status: 204 } }
    renderAt('/w/w1/inbox')
    expect(await screen.findByText('WN-1 was assigned to you: Fix it')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Mark all as read' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Mark all as read' })).toBeDisabled())
  })
})

describe('billing', () => {
  const owner = { id: 'w1', name: 'Acme', slug: 'acme', role: 'Owner', createdAt: '2026-01-01T00:00:00Z' }
  const plans = [
    { plan: 'Free', seats: 5, projects: 3, workItems: 500, unitAmountCents: 0, currency: 'usd', purchasable: false },
    { plan: 'Pro', seats: 25, projects: 50, workItems: null, unitAmountCents: 1200, currency: 'usd', purchasable: true },
    { plan: 'Business', seats: null, projects: null, workItems: null, unitAmountCents: 2400, currency: 'usd', purchasable: true },
  ]
  const free = {
    plan: 'Free', effectivePlan: 'Free', status: 'None', cancelAtPeriodEnd: false, currentPeriodEnd: null,
    usage: { seats: 5, projects: 1, workItems: 10 }, limits: plans[0], plans, stripeConfigured: true, hasCustomer: false,
  }

  function setup(role: string, status: unknown = free) {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: { ...owner, role } })
    routes['GET /api/v1/workspaces/w1/billing'] = () => ({ body: status })
    routes['GET /api/v1/workspaces/w1/notifications?unread=true'] = () => ({ body: { items: [], unread: 0 } })
  }

  it('shows plan, usage and prices and starts checkout for owners', async () => {
    setup('Owner')
    let sent: unknown
    routes['POST /api/v1/workspaces/w1/billing/checkout'] = (init) => { sent = JSON.parse(String(init?.body)); return { body: { url: 'about:blank#checkout' } } }
    const assign = vi.fn()
    vi.stubGlobal('location', { ...window.location, assign })
    renderAt('/w/w1/billing')
    expect(await screen.findByText('Plan: Free')).toBeInTheDocument()
    expect(screen.getByText(/\$12\.00/)).toBeInTheDocument()
    expect(screen.getByRole('progressbar', { name: 'Members and invitations used' })).toHaveAttribute('aria-valuenow', '5')
    await userEvent.click(screen.getByRole('button', { name: 'Upgrade to Pro' }))
    await waitFor(() => expect(assign).toHaveBeenCalledWith('about:blank#checkout'))
    expect(sent).toEqual({ plan: 'Pro' })
  })

  it('does not offer upgrades to admins', async () => {
    setup('Admin')
    renderAt('/w/w1/billing')
    expect(await screen.findByText('Plan: Free')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Upgrade to/ })).not.toBeInTheDocument()
    expect(screen.getByText('Only the workspace owner can change the plan.')).toBeInTheDocument()
  })

  it('hides the billing tab from plain members', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: { ...owner, role: 'Member' } })
    routes['GET /api/v1/workspaces/w1/notifications?unread=true'] = () => ({ body: { items: [], unread: 0 } })
    routes['GET /api/v1/workspaces/w1/dashboard'] = () => ({ body: { open: 0, done: 0, overdue: 0, dueSoon: 0, unassigned: 0, completedLast7Days: 0, byStatus: [], openByPriority: [], openByType: [], workload: [], trend: [], overdueItems: [] } })
    routes['GET /api/v1/workspaces/w1/projects'] = () => ({ body: [] })
    renderAt('/w/w1')
    await screen.findByRole('navigation', { name: 'Workspace' })
    expect(screen.queryByRole('link', { name: 'Billing' })).not.toBeInTheDocument()
  })

  it('warns about failed payments and offers the billing portal', async () => {
    setup('Owner', { ...free, plan: 'Pro', effectivePlan: 'Pro', status: 'PastDue', hasCustomer: true, limits: plans[1], currentPeriodEnd: '2027-01-01T00:00:00Z' })
    renderAt('/w/w1/billing')
    expect(await screen.findByText(/last payment failed/i)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Manage billing' })).toBeInTheDocument()
  })

  it('shows the checkout result banners', async () => {
    setup('Owner')
    renderAt('/w/w1/billing?checkout=cancelled')
    expect(await screen.findByText(/Nothing was charged/)).toBeInTheDocument()
  })

  it('points to the plans page when a limit is reached', async () => {
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: { ...owner, role: 'Admin' } })
    routes['GET /api/v1/workspaces/w1/notifications?unread=true'] = () => ({ body: { items: [], unread: 0 } })
    routes['GET /api/v1/workspaces/w1/projects?includeArchived=true'] = () => ({ body: [] })
    routes['GET /api/v1/workspaces/w1/projects'] = () => ({ body: [] })
    routes['POST /api/v1/workspaces/w1/projects'] = () => ({ status: 402, body: { title: 'Your plan allows 3 active projects. Archive one or upgrade.', code: 'plan_limit_reached' } })
    renderAt('/w/w1/projects')
    await userEvent.type(await screen.findByLabelText(/key/i), 'ABC')
    await userEvent.type(screen.getByLabelText(/^name/i), 'Fourth')
    await userEvent.click(screen.getByRole('button', { name: /create/i }))
    expect(await screen.findByText(/allows 3 active projects/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'View plans' })).toHaveAttribute('href', '/w/w1/billing')
  })
})

describe('app shell', () => {
  const ws = { id: 'w1', name: 'Acme', slug: 'acme', role: 'Admin', createdAt: '2026-01-01T00:00:00Z' }
  const emptyDash = { open: 0, done: 0, overdue: 0, dueSoon: 0, unassigned: 0, completedLast7Days: 0, byStatus: [], openByPriority: [], openByType: [], workload: [], trend: [], overdueItems: [] }
  const setup = (role: string) => {
    localStorage.clear()
    routes['GET /api/v1/auth/me'] = () => ({ body: me })
    routes['GET /api/v1/workspaces/w1'] = () => ({ body: { ...ws, role } })
    routes['GET /api/v1/workspaces/w1/notifications?unread=true'] = () => ({ body: { items: [], unread: 0 } })
    routes['GET /api/v1/workspaces/w1/dashboard'] = () => ({ body: emptyDash })
    routes['GET /api/v1/workspaces/w1/projects'] = () => ({ body: [] })
  }

  it('lists every workspace destination for admins', async () => {
    setup('Admin')
    renderAt('/w/w1')
    const nav = await screen.findByRole('navigation', { name: 'Workspace' })
    for (const name of ['Overview', 'Inbox', 'Projects', 'My work', 'All work', 'Members', 'Teams', 'Billing', 'Settings']) {
      expect(within(nav).getByRole('link', { name })).toBeInTheDocument()
    }
  })

  it('hides admin destinations from members', async () => {
    setup('Member')
    renderAt('/w/w1')
    const nav = await screen.findByRole('navigation', { name: 'Workspace' })
    expect(within(nav).queryByRole('link', { name: 'Settings' })).not.toBeInTheDocument()
    expect(within(nav).getByRole('link', { name: 'Members' })).toBeInTheDocument()
  })

  it('opens the navigation drawer on small screens and remembers collapse', async () => {
    setup('Admin')
    renderAt('/w/w1')
    await screen.findByRole('navigation', { name: 'Workspace' })
    const open = screen.getByRole('button', { name: 'Open navigation' })
    expect(open).toHaveAttribute('aria-expanded', 'false')
    await userEvent.click(open)
    expect(open).toHaveAttribute('aria-expanded', 'true')
    await userEvent.click(screen.getByRole('link', { name: 'Projects' }))
    await waitFor(() => expect(open).toHaveAttribute('aria-expanded', 'false'))
    await userEvent.click(screen.getByRole('button', { name: /Collapse/ }))
    expect(localStorage.getItem('wn.sidebar')).toBe('collapsed')
  })

  it('switches between light and dark mode and remembers the choice', async () => {
    setup('Admin')
    document.documentElement.setAttribute('data-theme', 'light')
    renderAt('/w/w1')
    const toggle = await screen.findByRole('button', { name: 'Dark mode' })
    expect(toggle).toHaveAttribute('aria-pressed', 'false')
    await userEvent.click(toggle)
    expect(document.documentElement).toHaveAttribute('data-theme', 'dark')
    expect(localStorage.getItem('wn.theme')).toBe('dark')
    expect(toggle).toHaveAttribute('aria-pressed', 'true')
    await userEvent.click(toggle)
    expect(document.documentElement).toHaveAttribute('data-theme', 'light')
    expect(localStorage.getItem('wn.theme')).toBe('light')
  })

  it('shows an empty-state hint instead of blank panels on a new workspace', async () => {
    setup('Admin')
    renderAt('/w/w1')
    expect(await screen.findByText('No work yet')).toBeInTheDocument()
    expect(screen.getByText('Nothing is overdue')).toBeInTheDocument()
  })
})
