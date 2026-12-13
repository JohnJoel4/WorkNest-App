import { useState } from 'react'
import { Link, Navigate, Outlet, useNavigate, useParams } from 'react-router'
import { useUnread } from './useUnread'
import { useWorkspace, type WorkspaceCtx } from './useWorkspace'
import { del, get, patch, post, put } from '../api/client'
import { atLeast, canManage, ROLES, type Invitation, type Member, type Role, type Team, type Workspace } from '../api/types'
import { useAuth } from '../auth/useAuth'
import { AppShell } from '../components/AppShell'
import { Icon } from '../components/Icon'
import { fieldError, useAction, useLoad } from '../components/hooks'
import { useToast } from '../components/useToast'
import { Avatar, Card, ConfirmDialog, EmptyState, ErrorNote, Field, Hint, Loading, Notice, PageHeader } from '../components/ui'

const ROLE_HELP: Record<Role, string> = {
  Owner: 'Full control, including billing and deleting the workspace.',
  Admin: 'Manages projects, members below Admin, teams and billing.',
  Member: 'Creates and edits work items and comments.',
  Guest: 'Read-only access.',
}

export function WorkspacesPage() {
  const nav = useNavigate()
  const { data, error } = useLoad(() => get<Workspace[]>('/workspaces'), [])
  const [name, setName] = useState('')
  const create = useAction()
  return (
    <div className="narrow-stack">
      <PageHeader title="Your workspaces" description="A workspace is a shared home for your team's projects, work items and members. Pick one to continue, or create a new one." />
      <ErrorNote error={error} />
      {!data && !error && <Loading />}
      {data?.length === 0 && (
        <Card>
          <EmptyState icon="folder" title="You are not part of a workspace yet">Create your first workspace below, or ask a teammate to invite you.</EmptyState>
        </Card>
      )}
      {data && data.length > 0 && (
        <div className="grid">
          {data.map((w) => (
            <Link key={w.id} to={`/w/${w.id}`} className="card project-card" aria-label={`${w.name}, ${w.role}`}>
              <Avatar name={w.name} size={40} />
              <h2>{w.name}</h2>
              <span className="badge role">{w.role}</span>
            </Link>
          ))}
        </div>
      )}
      <Card title="Create a workspace" description="You will be its Owner. You can invite people right after.">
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
          <Field label="Workspace name" error={fieldError(create.error, 'name')}>
            <input required minLength={2} maxLength={80} placeholder="e.g. Acme Product Team" value={name} onChange={(e) => setName(e.target.value)} />
          </Field>
          <button className="primary" disabled={create.pending}><Icon name="plus" size={16} />Create</button>
        </form>
        <ErrorNote error={create.error && !fieldError(create.error, 'name') ? create.error : null} />
      </Card>
    </div>
  )
}

export function WorkspaceLayout() {
  const { workspaceId } = useParams()
  const { data, error, reload } = useLoad(() => get<Workspace>(`/workspaces/${workspaceId}`), [workspaceId])
  const [inboxTick, setInboxTick] = useState(0)
  const unread = useUnread(workspaceId ?? '', inboxTick)
  if (error) return <Navigate to="/" replace />
  if (!data) return <main className="bare-page"><Loading /></main>
  return (
    <AppShell workspace={data} unread={unread}>
      <Outlet context={{ workspace: data, reloadWorkspace: reload, inboxChanged: () => setInboxTick((t) => t + 1) } satisfies WorkspaceCtx} />
    </AppShell>
  )
}

export function MembersPage() {
  const { workspace } = useWorkspace()
  const { user } = useAuth()
  const toast = useToast()
  const base = `/workspaces/${workspace.id}`
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const canInvite = atLeast(workspace.role, 'Admin')
  const invites = useLoad(() => (canInvite ? get<Invitation[]>(`${base}/invitations`) : Promise.resolve([])), [base, canInvite])
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<Role>('Member')
  const [removing, setRemoving] = useState<Member | null>(null)
  const invite = useAction()
  const action = useAction()
  const grantable = ROLES.filter((r) => canManage(workspace.role, r))

  return (
    <>
      <PageHeader title="Members" description="People who can access this workspace. Roles decide what each person can do." />
      {canInvite && (
        <Card title="Invite people" description="They receive an email with a link to join. Invitations count toward your plan's member limit.">
          <form
            className="row"
            onSubmit={(e) => {
              e.preventDefault()
              void invite.run(async () => { await post(`${base}/invitations`, { email, role }); toast(`Invitation sent to ${email}`); setEmail(''); invites.reload() })
            }}
          >
            <Field label="Email address" error={fieldError(invite.error, 'email')}>
              <input type="email" required placeholder="name@company.com" value={email} onChange={(e) => setEmail(e.target.value)} />
            </Field>
            <Field label="Role" hint={ROLE_HELP[role]}>
              <select value={role} onChange={(e) => setRole(e.target.value as Role)}>
                {grantable.map((r) => <option key={r}>{r}</option>)}
              </select>
            </Field>
            <button className="primary" disabled={invite.pending}><Icon name="mail" size={16} />Send invitation</button>
          </form>
          <ErrorNote error={invite.error && !fieldError(invite.error, 'email') ? invite.error : null} />
          {invites.data && invites.data.length > 0 && (
            <>
              <hr className="divider" />
              <h3>Pending invitations</h3>
              <ul className="plain list">
                {invites.data.map((i) => (
                  <li key={i.id} className="list-row">
                    <span>{i.email} <span className="badge role">{i.role}</span> <span className="muted">· expires {new Date(i.expiresAt).toLocaleDateString()}</span></span>
                    <button className="link" onClick={() => void action.run(async () => { await del(`${base}/invitations/${i.id}`); toast('Invitation revoked'); invites.reload() })}>Revoke</button>
                  </li>
                ))}
              </ul>
            </>
          )}
        </Card>
      )}
      <Card flush>
        <ErrorNote error={members.error ?? action.error} />
        {!members.data && !members.error && <Loading />}
        <div className="table-wrap stack-table">
          <table>
            <thead><tr><th>Name</th><th>Email</th><th>Role <Hint text="Owner: full control. Admin: manage projects, members and billing. Member: edit work. Guest: read only." /></th><th /></tr></thead>
            <tbody>
              {members.data?.map((m) => {
                const manageable = canManage(workspace.role, m.role) && m.userId !== user?.id
                return (
                  <tr key={m.userId}>
                    <td><span className="assignee" style={{ color: 'var(--text)' }}><Avatar name={m.displayName} />{m.displayName}{m.userId === user?.id && <span className="muted">(you)</span>}</span></td>
                    <td data-label="Email">{m.email}</td>
                    <td data-label="Role">
                      {manageable ? (
                        <select
                          aria-label={`Role for ${m.displayName}`}
                          value={m.role}
                          onChange={(e) => void action.run(async () => { await patch(`${base}/members/${m.userId}`, { role: e.target.value }); toast(`${m.displayName} is now ${e.target.value}`); members.reload() })}
                        >
                          {grantable.map((r) => <option key={r}>{r}</option>)}
                        </select>
                      ) : <span className="badge role">{m.role}</span>}
                    </td>
                    <td className="right">
                      {manageable && <button className="danger" onClick={() => setRemoving(m)}>Remove</button>}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      </Card>
      {removing && (
        <ConfirmDialog
          title="Remove member"
          message={<>Remove <strong>{removing.displayName}</strong> from {workspace.name}? Their assigned work items become unassigned.</>}
          confirmLabel="Remove member"
          onCancel={() => setRemoving(null)}
          onConfirm={() => { const m = removing; setRemoving(null); void action.run(async () => { await del(`${base}/members/${m.userId}`); toast(`${m.displayName} was removed`); members.reload() }) }}
        />
      )}
    </>
  )
}

export function TeamsPage() {
  const { workspace } = useWorkspace()
  const toast = useToast()
  const base = `/workspaces/${workspace.id}`
  const canManageTeams = atLeast(workspace.role, 'Admin')
  const teams = useLoad(() => get<Team[]>(`${base}/teams`), [base])
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const [name, setName] = useState('')
  const [deleting, setDeleting] = useState<Team | null>(null)
  const create = useAction()
  const action = useAction()
  const nameOf = (id: string) => members.data?.find((m) => m.userId === id)?.displayName ?? 'Unknown'

  return (
    <>
      <PageHeader title="Teams" description="Group members into teams such as Design or Engineering, so everyone can see who works together." />
      {canManageTeams && (
        <Card title="Create a team">
          <form className="row" onSubmit={(e) => { e.preventDefault(); void create.run(async () => { await post(`${base}/teams`, { name }); toast(`Team "${name}" created`); setName(''); teams.reload() }) }}>
            <Field label="Team name" error={fieldError(create.error, 'name')}>
              <input required minLength={2} maxLength={80} placeholder="e.g. Design" value={name} onChange={(e) => setName(e.target.value)} />
            </Field>
            <button className="primary" disabled={create.pending}><Icon name="plus" size={16} />Create team</button>
          </form>
          <ErrorNote error={create.error && !fieldError(create.error, 'name') ? create.error : null} />
        </Card>
      )}
      <ErrorNote error={teams.error ?? action.error} />
      {!teams.data && !teams.error && <Loading />}
      {teams.data?.length === 0 && <Card><EmptyState icon="team" title="No teams yet">{canManageTeams ? 'Create your first team above.' : 'An admin can create teams for this workspace.'}</EmptyState></Card>}
      <div className="grid two">
        {teams.data?.map((t) => (
          <Card key={t.id} title={t.name} description={t.description ?? `${t.memberIds.length} member${t.memberIds.length === 1 ? '' : 's'}`} actions={canManageTeams && <button className="danger" onClick={() => setDeleting(t)}>Delete</button>}>
            {t.memberIds.length === 0 && <p className="muted">No members yet.</p>}
            <ul className="plain list">
              {t.memberIds.map((id) => (
                <li key={id} className="list-row">
                  <span className="assignee" style={{ color: 'var(--text)' }}><Avatar name={nameOf(id)} size={24} />{nameOf(id)}</span>
                  {canManageTeams && <button className="link" onClick={() => void action.run(async () => { await del(`${base}/teams/${t.id}/members/${id}`); teams.reload() })}>Remove</button>}
                </li>
              ))}
            </ul>
            {canManageTeams && (
              <>
                <hr className="divider" />
                <select
                  aria-label={`Add member to ${t.name}`}
                  value=""
                  onChange={(e) => void action.run(async () => { await put(`${base}/teams/${t.id}/members/${e.target.value}`); teams.reload() })}
                >
                  <option value="">Add a member…</option>
                  {members.data?.filter((m) => !t.memberIds.includes(m.userId)).map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}
                </select>
              </>
            )}
          </Card>
        ))}
      </div>
      {deleting && (
        <ConfirmDialog
          title="Delete team" message={<>Delete the team <strong>{deleting.name}</strong>? Members stay in the workspace.</>} confirmLabel="Delete team"
          onCancel={() => setDeleting(null)}
          onConfirm={() => { const t = deleting; setDeleting(null); void action.run(async () => { await del(`${base}/teams/${t.id}`); toast('Team deleted'); teams.reload() }) }}
        />
      )}
    </>
  )
}

export function WorkspaceSettingsPage() {
  const { workspace, reloadWorkspace } = useWorkspace()
  const nav = useNavigate()
  const toast = useToast()
  const base = `/workspaces/${workspace.id}`
  const [name, setName] = useState(workspace.name)
  const [confirm, setConfirm] = useState<'leave' | 'delete' | null>(null)
  const rename = useAction()
  const leave = useAction()
  const remove = useAction()
  const isOwner = workspace.role === 'Owner'
  return (
    <>
      <PageHeader title="Workspace settings" description="Manage the name of this workspace and your membership." />
      <Card title="General">
        <form className="row" onSubmit={(e) => { e.preventDefault(); void rename.run(async () => { await patch(`${base}`, { name }); toast('Workspace renamed'); reloadWorkspace() }) }}>
          <Field label="Workspace name" error={fieldError(rename.error, 'name')}>
            <input required minLength={2} maxLength={80} value={name} disabled={!isOwner} onChange={(e) => setName(e.target.value)} />
          </Field>
          <button className="primary" disabled={!isOwner || rename.pending}>Save</button>
        </form>
        {!isOwner && <p className="muted">Only owners can rename the workspace.</p>}
      </Card>
      <Card title="Leave workspace" description="You will lose access to its projects and work items. An owner can invite you back.">
        <ErrorNote error={leave.error} />
        <button className="danger" onClick={() => setConfirm('leave')}>Leave workspace</button>
      </Card>
      {isOwner && (
        <section className="card danger-zone">
          <header className="card-head"><div><h2>Delete workspace</h2><p className="muted">Permanently deletes this workspace and everything in it. This cannot be undone.</p></div></header>
          <ErrorNote error={remove.error} />
          <button className="danger solid" onClick={() => setConfirm('delete')}>Delete workspace</button>
        </section>
      )}
      {!isOwner && <Notice>Owners also have the option to delete the workspace.</Notice>}
      {confirm === 'leave' && (
        <ConfirmDialog title="Leave workspace" message={<>Leave <strong>{workspace.name}</strong>?</>} confirmLabel="Leave" onCancel={() => setConfirm(null)}
          onConfirm={() => { setConfirm(null); void leave.run(async () => { await post(`${base}/leave`); nav('/') }) }} />
      )}
      {confirm === 'delete' && (
        <ConfirmDialog title="Delete workspace" message={<>Delete <strong>{workspace.name}</strong> and all its data? This cannot be undone.</>} confirmLabel="Delete workspace" onCancel={() => setConfirm(null)}
          onConfirm={() => { setConfirm(null); void remove.run(async () => { await del(base); nav('/') }) }} />
      )}
    </>
  )
}
