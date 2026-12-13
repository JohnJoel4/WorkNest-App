import { useState } from 'react'
import { Link, NavLink, Navigate, Outlet, useNavigate, useParams } from 'react-router'
import { useWorkspace, type WorkspaceCtx } from './useWorkspace'
import { del, get, patch, post, put } from '../api/client'
import { atLeast, canManage, ROLES, type Invitation, type Member, type Role, type Team, type Workspace } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { fieldError, useAction, useLoad } from '../components/hooks'
import { Card, ErrorNote, Field } from '../components/ui'

export function WorkspacesPage() {
  const nav = useNavigate()
  const { data, error } = useLoad(() => get<Workspace[]>('/workspaces'), [])
  const [name, setName] = useState('')
  const create = useAction()
  return (
    <main className="page narrow">
      <Card title="Your workspaces">
        <ErrorNote error={error} />
        {data?.length === 0 && <p className="muted">You are not part of a workspace yet. Create one to get started.</p>}
        <ul className="plain list">
          {data?.map((w) => (
            <li key={w.id}>
              <Link to={`/w/${w.id}`}>{w.name}</Link> <span className="badge">{w.role}</span>
            </li>
          ))}
        </ul>
      </Card>
      <Card title="Create a workspace">
        <form
          className="row"
          onSubmit={(e) => {
            e.preventDefault()
            void create.run(async () => {
              const ws = await post<Workspace>('/workspaces', { name })
              nav(`/w/${ws.id}`)
            })
          }}
        >
          <ErrorNote error={create.error && !fieldError(create.error, 'name') ? create.error : null} />
          <Field label="Workspace name" error={fieldError(create.error, 'name')}>
            <input required minLength={2} maxLength={80} value={name} onChange={(e) => setName(e.target.value)} />
          </Field>
          <button className="primary" disabled={create.pending}>Create</button>
        </form>
      </Card>
    </main>
  )
}


export function WorkspaceLayout() {
  const { workspaceId } = useParams()
  const { data, error, reload } = useLoad(() => get<Workspace>(`/workspaces/${workspaceId}`), [workspaceId])
  if (error) return <Navigate to="/" replace />
  if (!data) return <main className="page"><p className="muted">Loading…</p></main>
  return (
    <div className="page">
      <h1>{data.name} <span className="badge">{data.role}</span></h1>
      <nav className="tabs" aria-label="Workspace">
        <NavLink to="." end>Overview</NavLink>
        <NavLink to="projects">Projects</NavLink>
        <NavLink to="mine">My work</NavLink>
        <NavLink to="work">All work</NavLink>
        <NavLink to="members">Members</NavLink>
        <NavLink to="teams">Teams</NavLink>
        {atLeast(data.role, 'Admin') && <NavLink to="settings">Settings</NavLink>}
      </nav>
      <Outlet context={{ workspace: data, reloadWorkspace: reload } satisfies WorkspaceCtx} />
    </div>
  )
}

export function OverviewPage() {
  const { workspace } = useWorkspace()
  const members = useLoad(() => get<Member[]>(`/workspaces/${workspace.id}/members`), [workspace.id])
  const teams = useLoad(() => get<Team[]>(`/workspaces/${workspace.id}/teams`), [workspace.id])
  return (
    <div className="grid">
      <Card title="Members"><p className="stat">{members.data?.length ?? '–'}</p></Card>
      <Card title="Teams"><p className="stat">{teams.data?.length ?? '–'}</p></Card>
      <Card title="Your role"><p className="stat small">{workspace.role}</p></Card>
    </div>
  )
}

export function MembersPage() {
  const { workspace } = useWorkspace()
  const { user } = useAuth()
  const base = `/workspaces/${workspace.id}`
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const canInvite = atLeast(workspace.role, 'Admin')
  const invites = useLoad(() => (canInvite ? get<Invitation[]>(`${base}/invitations`) : Promise.resolve([])), [base, canInvite])
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<Role>('Member')
  const invite = useAction()
  const action = useAction()
  const grantable = ROLES.filter((r) => canManage(workspace.role, r))

  return (
    <>
      <Card title="Members">
        <ErrorNote error={members.error ?? action.error} />
        <table>
          <thead><tr><th>Name</th><th>Email</th><th>Role</th><th /></tr></thead>
          <tbody>
            {members.data?.map((m) => {
              const manageable = canManage(workspace.role, m.role) && m.userId !== user?.id
              return (
                <tr key={m.userId}>
                  <td>{m.displayName}{m.userId === user?.id && <span className="muted"> (you)</span>}</td>
                  <td>{m.email}</td>
                  <td>
                    {manageable ? (
                      <select
                        aria-label={`Role for ${m.displayName}`}
                        value={m.role}
                        onChange={(e) => void action.run(async () => { await patch(`${base}/members/${m.userId}`, { role: e.target.value }); members.reload() })}
                      >
                        {grantable.map((r) => <option key={r}>{r}</option>)}
                      </select>
                    ) : m.role}
                  </td>
                  <td className="right">
                    {manageable && (
                      <button className="danger" onClick={() => void action.run(async () => { await del(`${base}/members/${m.userId}`); members.reload() })}>Remove</button>
                    )}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </Card>

      {canInvite && (
        <Card title="Invite people">
          <form
            className="row"
            onSubmit={(e) => {
              e.preventDefault()
              void invite.run(async () => { await post(`${base}/invitations`, { email, role }); setEmail(''); invites.reload() })
            }}
          >
            <Field label="Email" error={fieldError(invite.error, 'email')}>
              <input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} />
            </Field>
            <Field label="Role">
              <select value={role} onChange={(e) => setRole(e.target.value as Role)}>
                {grantable.map((r) => <option key={r}>{r}</option>)}
              </select>
            </Field>
            <button className="primary" disabled={invite.pending}>Send invitation</button>
          </form>
          <ErrorNote error={invite.error && !fieldError(invite.error, 'email') ? invite.error : null} />
          {invites.data && invites.data.length > 0 && (
            <>
              <h3>Pending invitations</h3>
              <ul className="plain list">
                {invites.data.map((i) => (
                  <li key={i.id}>
                    {i.email} <span className="badge">{i.role}</span>
                    <button className="link" onClick={() => void action.run(async () => { await del(`${base}/invitations/${i.id}`); invites.reload() })}>Revoke</button>
                  </li>
                ))}
              </ul>
            </>
          )}
        </Card>
      )}
    </>
  )
}

export function TeamsPage() {
  const { workspace } = useWorkspace()
  const base = `/workspaces/${workspace.id}`
  const canManageTeams = atLeast(workspace.role, 'Admin')
  const teams = useLoad(() => get<Team[]>(`${base}/teams`), [base])
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const [name, setName] = useState('')
  const create = useAction()
  const action = useAction()
  const nameOf = (id: string) => members.data?.find((m) => m.userId === id)?.displayName ?? 'Unknown'

  return (
    <>
      {canManageTeams && (
        <Card title="Create a team">
          <form className="row" onSubmit={(e) => { e.preventDefault(); void create.run(async () => { await post(`${base}/teams`, { name }); setName(''); teams.reload() }) }}>
            <Field label="Team name" error={fieldError(create.error, 'name')}>
              <input required minLength={2} maxLength={80} value={name} onChange={(e) => setName(e.target.value)} />
            </Field>
            <button className="primary" disabled={create.pending}>Create team</button>
          </form>
          <ErrorNote error={create.error && !fieldError(create.error, 'name') ? create.error : null} />
        </Card>
      )}
      <ErrorNote error={teams.error ?? action.error} />
      {teams.data?.length === 0 && <p className="muted">No teams yet.</p>}
      {teams.data?.map((t) => (
        <Card key={t.id} title={t.name} actions={canManageTeams && <button className="danger" onClick={() => void action.run(async () => { await del(`${base}/teams/${t.id}`); teams.reload() })}>Delete</button>}>
          {t.description && <p>{t.description}</p>}
          <ul className="plain list">
            {t.memberIds.map((id) => (
              <li key={id}>
                {nameOf(id)}
                {canManageTeams && <button className="link" onClick={() => void action.run(async () => { await del(`${base}/teams/${t.id}/members/${id}`); teams.reload() })}>Remove</button>}
              </li>
            ))}
          </ul>
          {canManageTeams && (
            <select
              aria-label={`Add member to ${t.name}`}
              value=""
              onChange={(e) => void action.run(async () => { await put(`${base}/teams/${t.id}/members/${e.target.value}`); teams.reload() })}
            >
              <option value="">Add a member…</option>
              {members.data?.filter((m) => !t.memberIds.includes(m.userId)).map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}
            </select>
          )}
        </Card>
      ))}
    </>
  )
}

export function WorkspaceSettingsPage() {
  const { workspace, reloadWorkspace } = useWorkspace()
  const nav = useNavigate()
  const base = `/workspaces/${workspace.id}`
  const [name, setName] = useState(workspace.name)
  const rename = useAction()
  const leave = useAction()
  const remove = useAction()
  const isOwner = workspace.role === 'Owner'
  return (
    <>
      <Card title="General">
        <form className="row" onSubmit={(e) => { e.preventDefault(); void rename.run(async () => { await patch(`${base}`, { name }); reloadWorkspace() }) }}>
          <Field label="Workspace name" error={fieldError(rename.error, 'name')}>
            <input required minLength={2} maxLength={80} value={name} onChange={(e) => setName(e.target.value)} />
          </Field>
          <button className="primary" disabled={!isOwner || rename.pending}>Save</button>
        </form>
        {!isOwner && <p className="muted">Only owners can rename the workspace.</p>}
      </Card>
      <Card title="Leave workspace">
        <ErrorNote error={leave.error} />
        <button className="danger" onClick={() => void leave.run(async () => { await post(`${base}/leave`); nav('/') })}>Leave workspace</button>
      </Card>
      {isOwner && (
        <Card title="Delete workspace">
          <p>Permanently deletes this workspace and everything in it. This cannot be undone.</p>
          <ErrorNote error={remove.error} />
          <button className="danger" onClick={() => { if (window.confirm(`Delete "${workspace.name}" and all its data?`)) void remove.run(async () => { await del(base); nav('/') }) }}>Delete workspace</button>
        </Card>
      )}
    </>
  )
}
