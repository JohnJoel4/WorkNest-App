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

    expect(await screen.findByRole('link', { name: 'Acme' })).toBeInTheDocument()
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
