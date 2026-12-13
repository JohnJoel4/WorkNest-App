import { useMemo, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { del, get, patch, post, put } from '../api/client'
import {
  atLeast, ITEM_TYPES, PRIORITIES, STATUS_LABEL, STATUSES,
  type ItemStatus, type ItemType, type Member, type Paged, type PriorityLevel, type Project, type WorkItem,
} from '../api/types'
import { fieldError, useAction, useLoad } from '../components/hooks'
import { Card, ErrorNote, Field } from '../components/ui'
import { ItemRow, PriorityBadge } from '../components/work'
import { useWorkspace } from './useWorkspace'

export function ProjectsPage() {
  const { workspace } = useWorkspace()
  const base = `/workspaces/${workspace.id}`
  const [archived, setArchived] = useState(false)
  const projects = useLoad(() => get<Project[]>(`${base}/projects?includeArchived=${archived}`), [base, archived])
  const [form, setForm] = useState({ key: '', name: '' })
  const create = useAction()
  const canCreate = atLeast(workspace.role, 'Admin')
  return (
    <>
      {canCreate && (
        <Card title="New project">
          <form className="row" onSubmit={(e) => { e.preventDefault(); void create.run(async () => { await post(`${base}/projects`, form); setForm({ key: '', name: '' }); projects.reload() }) }}>
            <Field label="Name" error={fieldError(create.error, 'name')}><input required minLength={2} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></Field>
            <Field label="Key (2-6 letters)" error={fieldError(create.error, 'key')}><input required maxLength={6} value={form.key} onChange={(e) => setForm({ ...form, key: e.target.value.toUpperCase() })} /></Field>
            <button className="primary" disabled={create.pending}>Create project</button>
          </form>
          <ErrorNote error={create.error && !fieldError(create.error, 'name') && !fieldError(create.error, 'key') ? create.error : null} />
        </Card>
      )}
      <Card title="Projects" actions={<label className="muted"><input type="checkbox" checked={archived} onChange={(e) => setArchived(e.target.checked)} style={{ width: 'auto' }} /> Show archived</label>}>
        <ErrorNote error={projects.error} />
        {projects.data?.length === 0 && <p className="muted">No projects yet.{canCreate ? ' Create the first one above.' : ''}</p>}
        <ul className="plain list">
          {projects.data?.map((p) => (
            <li key={p.id}>
              <Link to={`/w/${workspace.id}/projects/${p.id}`}><strong>{p.key}</strong> {p.name}</Link>{' '}
              {p.status === 'Archived' && <span className="badge">Archived</span>}
              <span className="muted"> · {p.openItems} open of {p.totalItems}</span>
            </li>
          ))}
        </ul>
      </Card>
    </>
  )
}

interface Filters { q: string; status: string; type: string; priority: string; assignee: string; sort: string; dir: string; page: number }

function useFilters(defaults: Partial<Filters> = {}) {
  const [params, setParams] = useSearchParams()
  const f: Filters = {
    q: params.get('q') ?? '', status: params.get('status') ?? defaults.status ?? '', type: params.get('type') ?? '',
    priority: params.get('priority') ?? '', assignee: params.get('assignee') ?? '', sort: params.get('sort') ?? 'created',
    dir: params.get('dir') ?? 'desc', page: Number(params.get('page') ?? 1),
  }
  const set = (patchValues: Partial<Filters>) => {
    const next = { ...f, page: 1, ...patchValues }
    const sp = new URLSearchParams()
    Object.entries(next).forEach(([k, v]) => { if (v !== '' && v !== 1 && !(k === 'sort' && v === 'created') && !(k === 'dir' && v === 'desc')) sp.set(k, String(v)) })
    setParams(sp, { replace: true })
  }
  const query = useMemo(() => {
    const sp = new URLSearchParams()
    if (f.q) sp.set('q', f.q)
    if (f.status) sp.set('status', f.status)
    if (f.type) sp.set('type', f.type)
    if (f.priority) sp.set('priority', f.priority)
    if (f.assignee === 'none') sp.set('unassigned', 'true')
    else if (f.assignee === 'me') sp.set('mine', 'true')
    else if (f.assignee) sp.set('assigneeId', f.assignee)
    sp.set('sort', f.sort)
    sp.set('dir', f.dir)
    sp.set('page', String(f.page))
    return sp.toString()
  }, [f.q, f.status, f.type, f.priority, f.assignee, f.sort, f.dir, f.page])
  return { f, set, query }
}

function FilterBar({ f, set, members }: { f: Filters; set: (p: Partial<Filters>) => void; members: Member[] }) {
  return (
    <div className="filters">
      <input type="search" aria-label="Search" placeholder="Search title, description or key…" value={f.q} onChange={(e) => set({ q: e.target.value })} />
      <select aria-label="Status filter" value={f.status} onChange={(e) => set({ status: e.target.value })}>
        <option value="">Any status</option>
        {STATUSES.map((s) => <option key={s} value={s}>{STATUS_LABEL[s]}</option>)}
      </select>
      <select aria-label="Type filter" value={f.type} onChange={(e) => set({ type: e.target.value })}>
        <option value="">Any type</option>
        {ITEM_TYPES.map((t) => <option key={t}>{t}</option>)}
      </select>
      <select aria-label="Priority filter" value={f.priority} onChange={(e) => set({ priority: e.target.value })}>
        <option value="">Any priority</option>
        {PRIORITIES.map((p) => <option key={p}>{p}</option>)}
      </select>
      <select aria-label="Assignee filter" value={f.assignee} onChange={(e) => set({ assignee: e.target.value })}>
        <option value="">Anyone</option>
        <option value="me">Assigned to me</option>
        <option value="none">Unassigned</option>
        {members.map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}
      </select>
      <select aria-label="Sort by" value={f.sort} onChange={(e) => set({ sort: e.target.value })}>
        <option value="created">Created</option><option value="updated">Updated</option><option value="priority">Priority</option>
        <option value="status">Status</option><option value="due">Due date</option><option value="title">Title</option><option value="number">Number</option>
      </select>
      <button aria-label="Toggle sort direction" onClick={() => set({ dir: f.dir === 'desc' ? 'asc' : 'desc' })}>{f.dir === 'desc' ? '↓ Desc' : '↑ Asc'}</button>
    </div>
  )
}

function Pager({ data, f, set }: { data: Paged<WorkItem>; f: Filters; set: (p: Partial<Filters>) => void }) {
  const pages = Math.max(1, Math.ceil(data.total / data.pageSize))
  return (
    <div className="pager muted">
      <span>{data.total} item{data.total === 1 ? '' : 's'}</span>
      <button disabled={f.page <= 1} onClick={() => set({ page: f.page - 1 })}>Previous</button>
      <span>Page {f.page} of {pages}</span>
      <button disabled={f.page >= pages} onClick={() => set({ page: f.page + 1 })}>Next</button>
    </div>
  )
}

function ItemTable({ data, workspaceId }: { data: Paged<WorkItem>; workspaceId: string }) {
  if (data.items.length === 0) return <p className="muted">No work items match.</p>
  return (
    <table>
      <thead><tr><th>Key</th><th>Title</th><th>Type</th><th>Status</th><th>Priority</th><th>Assignee</th><th>Due</th></tr></thead>
      <tbody>{data.items.map((i) => <ItemRow key={i.id} item={i} workspaceId={workspaceId} />)}</tbody>
    </table>
  )
}

function Board({ items, workspaceId, onMove, canEdit }: { items: WorkItem[]; workspaceId: string; onMove: (id: string, s: ItemStatus) => void; canEdit: boolean }) {
  return (
    <div className="board">
      {STATUSES.map((s) => (
        <section key={s} className="column" aria-label={STATUS_LABEL[s]}>
          <h3>{STATUS_LABEL[s]} <span className="muted">{items.filter((i) => i.status === s).length}</span></h3>
          {items.filter((i) => i.status === s).map((i) => (
            <article key={i.id} className="tile">
              <Link to={`/w/${workspaceId}/items/${i.id}`}><strong>{i.key}</strong> {i.title}</Link>
              <div className="tile-meta"><PriorityBadge priority={i.priority} /><span className="muted">{i.assigneeName ?? 'Unassigned'}</span></div>
              {canEdit && (
                <select aria-label={`Move ${i.key}`} value={i.status} onChange={(e) => onMove(i.id, e.target.value as ItemStatus)}>
                  {STATUSES.map((x) => <option key={x} value={x}>{STATUS_LABEL[x]}</option>)}
                </select>
              )}
            </article>
          ))}
        </section>
      ))}
    </div>
  )
}

function NewItemForm({ project, base, members, onCreated }: { project: Project; base: string; members: Member[]; onCreated: () => void }) {
  const [form, setForm] = useState({ title: '', type: 'Task' as ItemType, priority: 'Medium' as PriorityLevel, assigneeId: '' })
  const act = useAction()
  return (
    <form className="row" onSubmit={(e) => {
      e.preventDefault()
      void act.run(async () => {
        await post(`${base}/projects/${project.id}/items`, { ...form, assigneeId: form.assigneeId || null })
        setForm({ ...form, title: '' })
        onCreated()
      })
    }}>
      <Field label="New work item" error={fieldError(act.error, 'title')}>
        <input required maxLength={200} placeholder="What needs to be done?" value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
      </Field>
      <Field label="Type"><select value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as ItemType })}>{ITEM_TYPES.map((t) => <option key={t}>{t}</option>)}</select></Field>
      <Field label="Priority"><select value={form.priority} onChange={(e) => setForm({ ...form, priority: e.target.value as PriorityLevel })}>{PRIORITIES.map((p) => <option key={p}>{p}</option>)}</select></Field>
      <Field label="Assignee"><select value={form.assigneeId} onChange={(e) => setForm({ ...form, assigneeId: e.target.value })}><option value="">Unassigned</option>{members.map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}</select></Field>
      <button className="primary" disabled={act.pending}>Add</button>
      {act.error && !fieldError(act.error, 'title') ? <ErrorNote error={act.error} /> : null}
    </form>
  )
}

export function ProjectPage() {
  const { workspace } = useWorkspace()
  const { projectId } = useParams()
  const nav = useNavigate()
  const base = `/workspaces/${workspace.id}`
  const project = useLoad(() => get<Project>(`${base}/projects/${projectId}`), [base, projectId])
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const { f, set, query } = useFilters()
  const [view, setView] = useState<'list' | 'board'>('list')
  const items = useLoad(() => get<Paged<WorkItem>>(`${base}/projects/${projectId}/items?${query}${view === 'board' ? '&pageSize=100' : ''}`), [base, projectId, query, view])
  const action = useAction()
  const canEdit = atLeast(workspace.role, 'Member') && project.data?.status === 'Active'
  const canAdmin = atLeast(workspace.role, 'Admin')

  if (project.error) return <ErrorNote error={project.error} />
  if (!project.data) return <p className="muted">Loading…</p>
  const p = project.data
  return (
    <>
      <Card
        title={`${p.key} · ${p.name}`}
        actions={
          <div className="row">
            <div role="group" aria-label="View">
              <button aria-pressed={view === 'list'} onClick={() => setView('list')}>List</button>
              <button aria-pressed={view === 'board'} onClick={() => setView('board')}>Board</button>
            </div>
            {canAdmin && <button onClick={() => void action.run(async () => { await put(`${base}/projects/${p.id}`, { name: p.name, description: p.description, status: p.status === 'Active' ? 'Archived' : 'Active' }); project.reload() })}>{p.status === 'Active' ? 'Archive' : 'Unarchive'}</button>}
            {canAdmin && <button className="danger" onClick={() => { if (window.confirm(`Delete project ${p.key} and all its work items?`)) void action.run(async () => { await del(`${base}/projects/${p.id}`); nav(`/w/${workspace.id}/projects`) }) }}>Delete</button>}
          </div>
        }
      >
        {p.status === 'Archived' && <p className="banner">This project is archived and read-only.</p>}
        <ErrorNote error={action.error} />
        {canEdit && <NewItemForm project={p} base={base} members={members.data ?? []} onCreated={() => { items.reload(); project.reload() }} />}
      </Card>
      <Card>
        <FilterBar f={f} set={set} members={members.data ?? []} />
        <ErrorNote error={items.error} />
        {items.data && (view === 'list'
          ? (<><ItemTable data={items.data} workspaceId={workspace.id} /><Pager data={items.data} f={f} set={set} /></>)
          : <Board items={items.data.items} workspaceId={workspace.id} canEdit={canEdit}
              onMove={(id, status) => void action.run(async () => { await patch(`${base}/items/${id}`, { status }); items.reload() })} />)}
      </Card>
    </>
  )
}

/** Workspace-wide search across all projects; also serves "My work" via the `mine` default. */
export function WorkSearchPage({ mine = false }: { mine?: boolean }) {
  const { workspace } = useWorkspace()
  const base = `/workspaces/${workspace.id}`
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const { f, set, query } = useFilters()
  const effective = mine ? `${query}&mine=true` : query
  const items = useLoad(() => get<Paged<WorkItem>>(`${base}/items?${effective}`), [base, effective, mine])
  return (
    <Card title={mine ? 'Assigned to me' : 'All work'}>
      <FilterBar f={f} set={set} members={members.data ?? []} />
      <ErrorNote error={items.error} />
      {items.data && (<><ItemTable data={items.data} workspaceId={workspace.id} /><Pager data={items.data} f={f} set={set} /></>)}
    </Card>
  )
}
