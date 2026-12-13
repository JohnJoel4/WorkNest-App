import { useMemo, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { del, get, patch, post, put } from '../api/client'
import {
  atLeast, ITEM_TYPES, PRIORITIES, STATUS_LABEL, STATUSES,
  type ItemStatus, type ItemType, type Member, type Paged, type PriorityLevel, type Project, type WorkItem,
} from '../api/types'
import { fieldError, useAction, useLoad } from '../components/hooks'
import { Icon } from '../components/Icon'
import { useToast } from '../components/useToast'
import { Card, ConfirmDialog, EmptyState, ErrorNote, Field, Loading, Notice, PageHeader, Segmented } from '../components/ui'
import { Assignee, ItemRow, PriorityBadge } from '../components/work'
import { useWorkspace } from './useWorkspace'

export function ProjectsPage() {
  const { workspace } = useWorkspace()
  const toast = useToast()
  const base = `/workspaces/${workspace.id}`
  const [archived, setArchived] = useState(false)
  const projects = useLoad(() => get<Project[]>(`${base}/projects?includeArchived=${archived}`), [base, archived])
  const [form, setForm] = useState({ key: '', name: '' })
  const create = useAction()
  const canCreate = atLeast(workspace.role, 'Admin')
  return (
    <>
      <PageHeader
        title="Projects"
        description="A project groups related work items, like a product, a campaign or a client. Open one to add tasks and track progress."
        actions={<label className="checkbox-line"><input type="checkbox" checked={archived} onChange={(e) => setArchived(e.target.checked)} /> Show archived</label>}
      />
      {canCreate && (
        <Card title="New project" description="The key (for example WEB) becomes the prefix of every item, such as WEB-12.">
          <form className="row" onSubmit={(e) => { e.preventDefault(); void create.run(async () => { await post(`${base}/projects`, form); toast(`Project "${form.name}" created`); setForm({ key: '', name: '' }); projects.reload() }) }}>
            <Field label="Name" error={fieldError(create.error, 'name')}><input required minLength={2} placeholder="e.g. Website relaunch" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></Field>
            <Field label="Key (2-6 letters)" error={fieldError(create.error, 'key')}><input required maxLength={6} placeholder="WEB" value={form.key} onChange={(e) => setForm({ ...form, key: e.target.value.toUpperCase() })} /></Field>
            <button className="primary" disabled={create.pending}><Icon name="plus" size={16} />Create project</button>
          </form>
          <ErrorNote error={create.error && !fieldError(create.error, 'name') && !fieldError(create.error, 'key') ? create.error : null} />
        </Card>
      )}
      <ErrorNote error={projects.error} />
      {!projects.data && !projects.error && <Loading />}
      {projects.data?.length === 0 && (
        <Card><EmptyState icon="folder" title="No projects yet">{canCreate ? 'Create the first project above to start tracking work.' : 'An admin needs to create a project before work can be tracked.'}</EmptyState></Card>
      )}
      <div className="grid">
        {projects.data?.map((p) => {
          const done = p.totalItems - p.openItems
          return (
            <Link key={p.id} to={`/w/${workspace.id}/projects/${p.id}`} className="card project-card">
              <div className="list-row"><span className="project-key">{p.key}</span>{p.status === 'Archived' && <span className="badge plain">Archived</span>}</div>
              <h2>{p.name}</h2>
              <p className="muted">{p.description ?? 'No description'}</p>
              <p className="muted">{p.openItems} open · {done} done · {p.totalItems} total</p>
              <div className="progress" aria-hidden="true"><span style={{ width: `${p.totalItems ? (done / p.totalItems) * 100 : 0}%` }} /></div>
            </Link>
          )
        })}
      </div>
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
      <div className="search">
        <Icon name="search" size={16} />
        <input type="search" aria-label="Search" placeholder="Search title, description or key…" value={f.q} onChange={(e) => set({ q: e.target.value })} />
      </div>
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
        <option value="created">Sort: Created</option><option value="updated">Sort: Updated</option><option value="priority">Sort: Priority</option>
        <option value="status">Sort: Status</option><option value="due">Sort: Due date</option><option value="title">Sort: Title</option><option value="number">Sort: Number</option>
      </select>
      <button className="subtle" aria-label="Toggle sort direction" onClick={() => set({ dir: f.dir === 'desc' ? 'asc' : 'desc' })}>{f.dir === 'desc' ? '↓ Desc' : '↑ Asc'}</button>
    </div>
  )
}

function Pager({ data, f, set }: { data: Paged<WorkItem>; f: Filters; set: (p: Partial<Filters>) => void }) {
  const pages = Math.max(1, Math.ceil(data.total / data.pageSize))
  return (
    <div className="pager">
      <span>{data.total} item{data.total === 1 ? '' : 's'}</span>
      <div>
        <button className="subtle" disabled={f.page <= 1} onClick={() => set({ page: f.page - 1 })}>Previous</button>
        <span>Page {f.page} of {pages}</span>
        <button className="subtle" disabled={f.page >= pages} onClick={() => set({ page: f.page + 1 })}>Next</button>
      </div>
    </div>
  )
}

function ItemTable({ data, workspaceId, hint }: { data: Paged<WorkItem>; workspaceId: string; hint?: string }) {
  if (data.items.length === 0) return <EmptyState icon="search" title="No work items match.">{hint ?? 'Try clearing a filter or searching for something else.'}</EmptyState>
  return (
    <div className="table-wrap stack-table">
      <table>
        <thead><tr><th>Key</th><th>Title</th><th>Type</th><th>Status</th><th>Priority</th><th>Assignee</th><th>Due</th></tr></thead>
        <tbody>{data.items.map((i) => <ItemRow key={i.id} item={i} workspaceId={workspaceId} />)}</tbody>
      </table>
    </div>
  )
}

function Board({ items, workspaceId, onMove, canEdit }: { items: WorkItem[]; workspaceId: string; onMove: (id: string, s: ItemStatus) => void; canEdit: boolean }) {
  const [dragId, setDragId] = useState<string | null>(null)
  const [over, setOver] = useState<ItemStatus | null>(null)
  const drop = (s: ItemStatus) => {
    const moved = items.find((i) => i.id === dragId)
    setDragId(null); setOver(null)
    if (moved && moved.status !== s) onMove(moved.id, s)
  }
  return (
    <>
    {canEdit && <p className="muted board-hint">Drag a card to another column to change its status, or use the menu on the card.</p>}
    <div className="board">
      {STATUSES.map((s) => (
        <section
          key={s}
          className={`column${over === s && dragId ? ' drop' : ''}`}
          aria-label={STATUS_LABEL[s]}
          onDragOver={canEdit ? (e) => { e.preventDefault(); setOver(s) } : undefined}
          onDragLeave={canEdit ? (e) => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setOver(null) } : undefined}
          onDrop={canEdit ? (e) => { e.preventDefault(); drop(s) } : undefined}
        >
          <h3>{STATUS_LABEL[s]} <span className="count neutral">{items.filter((i) => i.status === s).length}</span></h3>
          {items.filter((i) => i.status === s).map((i) => (
            <article
              key={i.id}
              className={`tile${canEdit ? ' draggable' : ''}${dragId === i.id ? ' dragging' : ''}`}
              draggable={canEdit}
              onDragStart={canEdit ? (e) => { e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', i.id); setDragId(i.id) } : undefined}
              onDragEnd={() => { setDragId(null); setOver(null) }}
            >
              <Link to={`/w/${workspaceId}/items/${i.id}`}><span className="item-key">{i.key}</span>{i.title}</Link>
              <div className="tile-meta"><PriorityBadge priority={i.priority} /><Assignee name={i.assigneeName} /></div>
              {canEdit && (
                <select aria-label={`Move ${i.key}`} value={i.status} onChange={(e) => onMove(i.id, e.target.value as ItemStatus)}>
                  {STATUSES.map((x) => <option key={x} value={x}>{STATUS_LABEL[x]}</option>)}
                </select>
              )}
            </article>
          ))}
          {items.every((i) => i.status !== s) && <p className="muted" style={{ padding: '0.25rem 0.35rem' }}>Nothing here.</p>}
        </section>
      ))}
    </div>
    </>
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
      <button className="primary" disabled={act.pending}><Icon name="plus" size={16} />Add</button>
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
  const [confirmDelete, setConfirmDelete] = useState(false)
  const canEdit = atLeast(workspace.role, 'Member') && project.data?.status === 'Active'
  const canAdmin = atLeast(workspace.role, 'Admin')

  if (project.error) return <ErrorNote error={project.error} />
  if (!project.data) return <Loading />
  const p = project.data
  return (
    <>
      <Link to={`/w/${workspace.id}/projects`} className="crumb-link"><Icon name="chevronLeft" size={14} />All projects</Link>
      <PageHeader
        title={`${p.key} · ${p.name}`}
        description={p.description ?? `${p.openItems} open of ${p.totalItems} work items.`}
        actions={
          <>
            <Segmented label="View" value={view} onChange={setView} options={[{ value: 'list', label: 'List', icon: 'list' }, { value: 'board', label: 'Board', icon: 'board' }]} />
            {canAdmin && <button className="subtle" onClick={() => void action.run(async () => { await put(`${base}/projects/${p.id}`, { name: p.name, description: p.description, status: p.status === 'Active' ? 'Archived' : 'Active' }); project.reload() })}>{p.status === 'Active' ? 'Archive' : 'Unarchive'}</button>}
            {canAdmin && <button className="danger" onClick={() => setConfirmDelete(true)}>Delete</button>}
          </>
        }
      />
      {p.status === 'Archived' && <Notice tone="warning">This project is archived and read-only.</Notice>}
      <ErrorNote error={action.error} />
      {canEdit && (
        <Card title="Add work item" description="Type a title and press Add. You can set details such as a description or due date on the item itself.">
          <NewItemForm project={p} base={base} members={members.data ?? []} onCreated={() => { items.reload(); project.reload() }} />
        </Card>
      )}
      <Card flush>
        <FilterBar f={f} set={set} members={members.data ?? []} />
        <ErrorNote error={items.error} />
        {!items.data && !items.error && <Loading />}
        {items.data && (view === 'list'
          ? (<><ItemTable data={items.data} workspaceId={workspace.id} hint={canEdit ? 'Add the first work item above.' : undefined} /><Pager data={items.data} f={f} set={set} /></>)
          : <Board items={items.data.items} workspaceId={workspace.id} canEdit={canEdit}
              onMove={(id, status) => void action.run(async () => { await patch(`${base}/items/${id}`, { status }); items.reload() })} />)}
      </Card>
      {confirmDelete && (
        <ConfirmDialog title="Delete project" message={<>Delete project <strong>{p.key}</strong> and all its work items? This cannot be undone.</>} confirmLabel="Delete project" onCancel={() => setConfirmDelete(false)}
          onConfirm={() => { setConfirmDelete(false); void action.run(async () => { await del(`${base}/projects/${p.id}`); nav(`/w/${workspace.id}/projects`) }) }} />
      )}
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
    <>
      <PageHeader
        title={mine ? 'My work' : 'All work'}
        description={mine ? 'Everything assigned to you across all projects. Open an item to update its status.' : 'Every work item in this workspace. Use the search and filters to narrow the list.'}
      />
      <Card flush>
        <FilterBar f={f} set={set} members={members.data ?? []} />
        <ErrorNote error={items.error} />
        {!items.data && !items.error && <Loading />}
        {items.data && (<><ItemTable data={items.data} workspaceId={workspace.id} hint={mine ? 'Nothing is assigned to you right now.' : undefined} /><Pager data={items.data} f={f} set={set} /></>)}
      </Card>
    </>
  )
}
