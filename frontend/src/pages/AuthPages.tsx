import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate, useSearchParams } from 'react-router'
import { ApiError, post } from '../api/client'
import { useAuth } from '../auth/useAuth'
import { fieldError, useAction } from '../components/hooks'
import { ThemeToggle } from '../components/ThemeToggle'
import { ErrorNote, Field } from '../components/ui'

function Shell({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <main className="auth-shell">
      <div className="auth-theme"><ThemeToggle /></div>
      <div className="auth-box">
        <div className="brand"><span className="brand-mark" aria-hidden>W</span><span>WorkNest</span></div>
        <section className="card auth-card">
          <h1>{title}</h1>
          {children}
        </section>
      </div>
    </main>
  )
}

export function LoginPage() {
  const { user, login } = useAuth()
  const nav = useNavigate()
  const location = useLocation()
  const next = (location.state as { from?: string } | null)?.from ?? '/'
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const { pending, error, run } = useAction()
  const [unconfirmed, setUnconfirmed] = useState(false)
  const [resent, setResent] = useState(false)

  if (user) return <Navigate to={next} replace />

  const submit = (e: FormEvent) => {
    e.preventDefault()
    setUnconfirmed(false)
    void run(async () => {
      try {
        await login(email, password)
        nav(next, { replace: true })
      } catch (err) {
        if (err instanceof ApiError && err.code === 'email_not_confirmed') setUnconfirmed(true)
        throw err
      }
    })
  }

  return (
    <Shell title="Sign in">
      <form onSubmit={submit} className="stack">
        <ErrorNote error={error} />
        {unconfirmed && (
          <p className="banner">
            Your email is not confirmed yet.{' '}
            <button type="button" className="link" disabled={resent} onClick={() => void post('/auth/resend-confirmation', { email }).then(() => setResent(true))}>
              {resent ? 'Confirmation email sent' : 'Resend confirmation email'}
            </button>
          </p>
        )}
        <Field label="Email">
          <input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} />
        </Field>
        <Field label="Password">
          <input type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
        </Field>
        <button className="primary" disabled={pending}>{pending ? 'Signing in…' : 'Sign in'}</button>
        <p className="muted">
          <Link to="/forgot-password">Forgot your password?</Link> · <Link to="/register">Create an account</Link>
        </p>
      </form>
    </Shell>
  )
}

export function RegisterPage() {
  const [form, setForm] = useState({ displayName: '', email: '', password: '' })
  const [done, setDone] = useState(false)
  const { pending, error, run } = useAction()
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [k]: e.target.value })

  if (done)
    return (
      <Shell title="Check your email">
        <p>
          If this address can be registered, we sent a confirmation link to <strong>{form.email}</strong>. The link is valid for two hours.
        </p>
        <Link to="/login">Back to sign in</Link>
      </Shell>
    )

  return (
    <Shell title="Create your account">
      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault()
          void run(async () => {
            await post('/auth/register', form)
            setDone(true)
          })
        }}
      >
        <ErrorNote error={error && !(error instanceof ApiError && Object.keys(error.fieldErrors).length) ? error : null} />
        <Field label="Your name" error={fieldError(error, 'displayName')}>
          <input required maxLength={100} value={form.displayName} onChange={set('displayName')} />
        </Field>
        <Field label="Work email" error={fieldError(error, 'email')}>
          <input type="email" autoComplete="username" required value={form.email} onChange={set('email')} />
        </Field>
        <Field label="Password (12+ characters, upper, lower, digit)" error={fieldError(error, 'password')}>
          <input type="password" autoComplete="new-password" required minLength={12} value={form.password} onChange={set('password')} />
        </Field>
        <button className="primary" disabled={pending}>{pending ? 'Creating…' : 'Create account'}</button>
        <p className="muted">
          Already have an account? <Link to="/login">Sign in</Link>
        </p>
      </form>
    </Shell>
  )
}

export function ConfirmEmailPage() {
  const [params] = useSearchParams()
  const [state, setState] = useState<'working' | 'ok' | 'failed'>('working')
  const started = useRef(false)
  useEffect(() => {
    // Confirmation tokens are single-use, so guard against React StrictMode running the effect twice.
    if (started.current) return
    started.current = true
    post('/auth/confirm-email', { userId: params.get('userId'), token: params.get('token') })
      .then(() => setState('ok'))
      .catch(() => setState('failed'))
  }, [params])
  return (
    <Shell title="Confirm email">
      {state === 'working' && <p>Confirming…</p>}
      {state === 'ok' && (
        <>
          <p>Your email is confirmed.</p>
          <Link to="/login">Sign in</Link>
        </>
      )}
      {state === 'failed' && (
        <>
          <p className="banner error">This confirmation link is invalid or has expired.</p>
          <Link to="/login">Go to sign in to request a new one</Link>
        </>
      )}
    </Shell>
  )
}

export function ForgotPasswordPage() {
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState(false)
  const { pending, error, run } = useAction()
  return (
    <Shell title="Reset your password">
      {sent ? (
        <p>If an account exists for {email}, a reset link is on its way. It is valid for two hours.</p>
      ) : (
        <form
          className="stack"
          onSubmit={(e) => {
            e.preventDefault()
            void run(async () => {
              await post('/auth/forgot-password', { email })
              setSent(true)
            })
          }}
        >
          <ErrorNote error={error} />
          <Field label="Email">
            <input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} />
          </Field>
          <button className="primary" disabled={pending}>Send reset link</button>
        </form>
      )}
      <p className="muted"><Link to="/login">Back to sign in</Link></p>
    </Shell>
  )
}

export function ResetPasswordPage() {
  const [params] = useSearchParams()
  const [password, setPassword] = useState('')
  const [done, setDone] = useState(false)
  const { pending, error, run } = useAction()
  if (done)
    return (
      <Shell title="Password updated">
        <p>You can now sign in with your new password.</p>
        <Link to="/login">Sign in</Link>
      </Shell>
    )
  return (
    <Shell title="Choose a new password">
      <form
        className="stack"
        onSubmit={(e) => {
          e.preventDefault()
          void run(async () => {
            await post('/auth/reset-password', { email: params.get('email'), token: params.get('token'), newPassword: password })
            setDone(true)
          })
        }}
      >
        <ErrorNote error={error && !fieldError(error, 'newPassword') ? error : null} />
        <Field label="New password" error={fieldError(error, 'newPassword')}>
          <input type="password" autoComplete="new-password" required minLength={12} value={password} onChange={(e) => setPassword(e.target.value)} />
        </Field>
        <button className="primary" disabled={pending}>Update password</button>
      </form>
    </Shell>
  )
}
