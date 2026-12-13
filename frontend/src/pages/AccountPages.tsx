import { useEffect, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { get, patch, post } from '../api/client'
import type { InvitationPreview, User, Workspace } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { fieldError, useAction } from '../components/hooks'
import { Card, ErrorNote, Field, Notice, PageHeader } from '../components/ui'

export function ProfilePage() {
  const { user, setUser, logout } = useAuth()
  const nav = useNavigate()
  const [displayName, setDisplayName] = useState(user?.displayName ?? '')
  const [jobTitle, setJobTitle] = useState(user?.jobTitle ?? '')
  const [pw, setPw] = useState({ currentPassword: '', newPassword: '' })
  const [saved, setSaved] = useState('')
  const profile = useAction()
  const password = useAction()
  const everywhere = useAction()
  return (
    <div className="narrow-stack">
      <PageHeader title="Profile" description="Your name, job title and sign-in security." />
      <Card title="Your details">
        <form className="stack" onSubmit={(e) => { e.preventDefault(); void profile.run(async () => { setUser(await patch<User>('/auth/me', { displayName, jobTitle })); setSaved('Profile saved.') }) }}>
          <Field label="Email"><input value={user?.email ?? ''} disabled /></Field>
          <Field label="Name" error={fieldError(profile.error, 'displayName')}><input required value={displayName} onChange={(e) => setDisplayName(e.target.value)} /></Field>
          <Field label="Job title"><input value={jobTitle} onChange={(e) => setJobTitle(e.target.value)} /></Field>
          <button className="primary" disabled={profile.pending}>Save profile</button>
          {saved && <Notice tone="success">{saved}</Notice>}
        </form>
      </Card>
      <Card title="Change password">
        <form className="stack" onSubmit={(e) => { e.preventDefault(); void password.run(async () => { await post('/auth/change-password', pw); setPw({ currentPassword: '', newPassword: '' }); setSaved('Password changed. Other sessions were signed out.') }) }}>
          <Field label="Current password" error={fieldError(password.error, 'currentPassword')}><input type="password" autoComplete="current-password" required value={pw.currentPassword} onChange={(e) => setPw({ ...pw, currentPassword: e.target.value })} /></Field>
          <Field label="New password" error={fieldError(password.error, 'newPassword')}><input type="password" autoComplete="new-password" required minLength={12} value={pw.newPassword} onChange={(e) => setPw({ ...pw, newPassword: e.target.value })} /></Field>
          <button className="primary" disabled={password.pending}>Change password</button>
        </form>
      </Card>
      <Card title="Sessions">
        <ErrorNote error={everywhere.error} />
        <button onClick={() => void everywhere.run(async () => { await post('/auth/sign-out-everywhere'); await logout().catch(() => undefined); nav('/login') })}>Sign out of all devices</button>
      </Card>
    </div>
  )
}

export function AcceptInvitationPage() {
  const [params] = useSearchParams()
  const token = params.get('token') ?? ''
  const nav = useNavigate()
  const [preview, setPreview] = useState<InvitationPreview | null>(null)
  const [invalid, setInvalid] = useState(false)
  const accept = useAction()
  useEffect(() => {
    get<InvitationPreview>(`/invitations/preview?token=${encodeURIComponent(token)}`).then(setPreview).catch(() => setInvalid(true))
  }, [token])
  return (
    <div className="narrow-stack">
      <PageHeader title="Workspace invitation" description="Join a workspace you were invited to." />
      <Card>
        {invalid && <div className="banner error" role="alert">This invitation is invalid, expired or was revoked.</div>}
        {preview && (
          <>
            <p>You have been invited to join <strong>{preview.workspaceName}</strong> as <strong>{preview.role}</strong>.</p>
            <p className="muted">This invitation is for {preview.email}. Sign in with that address to accept it.</p>
            <ErrorNote error={accept.error} />
            <button className="primary" disabled={accept.pending} onClick={() => void accept.run(async () => { const ws = await post<Workspace>('/invitations/accept', { token }); nav(`/w/${ws.id}`) })}>Accept invitation</button>
          </>
        )}
        <p className="muted"><Link to="/">Back to workspaces</Link></p>
      </Card>
    </div>
  )
}
