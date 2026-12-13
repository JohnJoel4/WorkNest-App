import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { del, get, patch, post, put } from '../api/client'
import {
  atLeast, ITEM_TYPES, PRIORITIES, STATUS_LABEL, STATUSES,
  type ActivityDto, type CommentDto, type ItemStatus, type ItemType, type Member, type PriorityLevel, type WorkItemDetail,
} from '../api/types'
import { useAuth } from '../auth/useAuth'
import { fieldError, useAction, useLoad } from '../components/hooks'
import { Icon } from '../components/Icon'
import { useToast } from '../components/useToast'
import { Avatar, Card, ConfirmDialog, EmptyState, ErrorNote, Field, Loading, Tabs } from '../components/ui'
import { PriorityBadge, StatusBadge } from '../components/work'
import { dateTime, formatActivity, isOverdue } from '../components/workFormat'
import { useWorkspace } from './useWorkspace'

export function ItemPage() {
  const { workspace } = useWorkspace()
  const { user } = useAuth()
  const toast = useToast()
  const { itemId } = useParams()
  const nav = useNavigate()
  const base = `/workspaces/${workspace.id}`
  const detail = useLoad(() => get<WorkItemDetail>(`${base}/items/${itemId}`), [base, itemId])
  const members = useLoad(() => get<Member[]>(`${base}/members`), [base])
  const comments = useLoad(() => get<CommentDto[]>(`${base}/items/${itemId}/comments`), [base, itemId])
  const activity = useLoad(() => get<ActivityDto[]>(`${base}/items/${itemId}/activity`), [base, itemId])
  const save = useAction()
  const comment = useAction()
  const sub = useAction()
  const [tab, setTab] = useState<'comments' | 'activity'>('comments')
  const [newComment, setNewComment] = useState('')
  const [subTitle, setSubTitle] = useState('')
  const [editingDesc, setEditingDesc] = useState(false)
  const [desc, setDesc] = useState('')
  const [title, setTitle] = useState<string | null>(null)
  const [editing, setEditing] = useState<{ id: string; body: string } | null>(null)
  const [confirm, setConfirm] = useState<{ kind: 'item' } | { kind: 'comment'; id: string } | null>(null)

  if (detail.error) return <ErrorNote error={detail.error} />
  if (!detail.data) return <Loading />
  const { item, subtasks, parent } = detail.data
  const canEdit = atLeast(workspace.role, 'Member')
  const canDelete = atLeast(workspace.role, 'Admin') || item.reporterId === user?.id
  const update = (body: Record<string, unknown>) =>
    void save.run(async () => { await patch(`${base}/items/${item.id}`, body); detail.reload(); activity.reload() })
  const late = isOverdue(item)

  return (
    <>
      <p className="muted" style={{ marginBottom: '0.5rem' }}>
        <Link to={`/w/${workspace.id}/projects/${item.projectId}`} className="crumb-link" style={{ marginBottom: 0 }}><Icon name="chevronLeft" size={14} />{item.projectKey}</Link>
        {parent && <> / <Link to={`/w/${workspace.id}/items/${parent.id}`}>{parent.key}</Link></>}
      </p>
      <div className="page-header" style={{ marginBottom: '1rem' }}>
        <div style={{ flex: 1, minWidth: '16rem' }}>
          <p className="muted" style={{ marginBottom: '0.15rem' }}><span className="item-key">{item.key}</span> · {item.type} · <StatusBadge status={item.status} /> <PriorityBadge priority={item.priority} /></p>
          <ErrorNote error={save.error && !fieldError(save.error, 'title') ? save.error : null} />
          {canEdit ? (
            <div className="title-field"><Field label={`${item.key} title`} error={fieldError(save.error, 'title')}>
              <input
                className="item-title"
                value={title ?? item.title}
                maxLength={200}
                onChange={(e) => setTitle(e.target.value)}
                onBlur={() => { if (title !== null && title !== item.title && title.trim()) update({ title }); setTitle(null) }}
              />
            </Field></div>
          ) : <h1>{item.title}</h1>}
        </div>
        {canDelete && <div className="page-actions"><button className="danger" onClick={() => setConfirm({ kind: 'item' })}><Icon name="trash" size={16} />Delete work item</button></div>}
      </div>

      <div className="two-col">
        <div>
          <Card title="Description" actions={canEdit && !editingDesc && <button className="subtle" onClick={() => { setDesc(detail.data?.description ?? ''); setEditingDesc(true) }}><Icon name="edit" size={15} />Edit</button>}>
            {editingDesc ? (
              <form className="stack" onSubmit={(e) => { e.preventDefault(); update({ description: desc }); setEditingDesc(false); toast('Description saved') }}>
                <textarea rows={6} value={desc} maxLength={20000} onChange={(e) => setDesc(e.target.value)} aria-label="Description" placeholder="Describe the goal, context and what done looks like." />
                <div className="row"><button className="primary">Save</button><button type="button" className="subtle" onClick={() => setEditingDesc(false)}>Cancel</button></div>
              </form>
            ) : <p className="prewrap" style={{ marginBottom: 0 }}>{detail.data.description ?? <span className="muted">No description yet.{canEdit ? ' Add one so teammates know what is expected.' : ''}</span>}</p>}
          </Card>

          {!item.parentId && (
            <Card title={`Subtasks${item.subtaskCount ? ` (${item.subtasksDone}/${item.subtaskCount} done)` : ''}`} description="Break the work into smaller steps. Tick a subtask when it is finished.">
              {item.subtaskCount > 0 && <div className="progress" aria-hidden="true" style={{ marginBottom: '0.75rem' }}><span style={{ width: `${(item.subtasksDone / item.subtaskCount) * 100}%` }} /></div>}
              {subtasks.length === 0 && <p className="muted">No subtasks yet.</p>}
              <div>
                {subtasks.map((s) => (
                  <div key={s.id} className={`subtask${s.status === 'Done' ? ' done' : ''}`}>
                    <input type="checkbox" aria-label={`Mark ${s.key} done`} disabled={!canEdit} checked={s.status === 'Done'}
                      onChange={(e) => void sub.run(async () => { await patch(`${base}/items/${s.id}`, { status: e.target.checked ? 'Done' : 'Todo' }); detail.reload() })} />
                    <span className="title"><Link to={`/w/${workspace.id}/items/${s.id}`}>{s.key}</Link> {s.title}</span>
                    <StatusBadge status={s.status} />
                  </div>
                ))}
              </div>
              {canEdit && (
                <form className="row" style={{ marginTop: '0.75rem' }} onSubmit={(e) => { e.preventDefault(); void sub.run(async () => { await post(`${base}/projects/${item.projectId}/items`, { type: 'Task', title: subTitle, priority: 'Medium', parentId: item.id }); setSubTitle(''); detail.reload(); activity.reload() }) }}>
                  <Field label="Add a subtask"><input required maxLength={200} placeholder="What is one step to get this done?" value={subTitle} onChange={(e) => setSubTitle(e.target.value)} /></Field>
                  <button className="primary" disabled={sub.pending}><Icon name="plus" size={16} />Add</button>
                </form>
              )}
              <ErrorNote error={sub.error} />
            </Card>
          )}

          <Card>
            <Tabs label="Discussion" value={tab} onChange={setTab} options={[{ value: 'comments', label: `Comments${comments.data ? ` (${comments.data.length})` : ''}` }, { value: 'activity', label: 'Activity' }]} />
            {tab === 'comments' && (
              <>
                <ErrorNote error={comments.error} />
                {comments.data?.length === 0 && <EmptyState icon="mail" title="No comments yet">{canEdit ? 'Start the conversation below.' : 'Comments from the team will appear here.'}</EmptyState>}
                <div>
                  {comments.data?.map((c) => (
                    <div key={c.id} className="comment">
                      <Avatar name={c.authorName} size={32} />
                      <div className="comment-body">
                        <div className="comment-head"><strong>{c.authorName}</strong><span className="muted">{dateTime(c.createdAt)}{c.editedAt ? ' (edited)' : ''}</span></div>
                        {editing?.id === c.id ? (
                          <form className="stack" onSubmit={(e) => { e.preventDefault(); const b = editing.body; if (b.trim()) void comment.run(async () => { await put(`${base}/comments/${c.id}`, { body: b }); setEditing(null); comments.reload() }) }}>
                            <textarea rows={3} aria-label="Edit comment" value={editing.body} onChange={(e) => setEditing({ id: c.id, body: e.target.value })} />
                            <div className="row"><button className="primary">Save</button><button type="button" className="subtle" onClick={() => setEditing(null)}>Cancel</button></div>
                          </form>
                        ) : <p className="prewrap">{c.body}</p>}
                        {editing?.id !== c.id && (c.authorId === user?.id || atLeast(workspace.role, 'Admin')) && atLeast(workspace.role, 'Member') && (
                          <div>
                            {c.authorId === user?.id && <button className="link" onClick={() => setEditing({ id: c.id, body: c.body })}>Edit</button>}
                            <button className="link" onClick={() => setConfirm({ kind: 'comment', id: c.id })}>Delete</button>
                          </div>
                        )}
                      </div>
                    </div>
                  ))}
                </div>
                {canEdit && (
                  <form className="stack" style={{ marginTop: '0.75rem' }} onSubmit={(e) => { e.preventDefault(); void comment.run(async () => { await post(`${base}/items/${item.id}/comments`, { body: newComment }); setNewComment(''); comments.reload(); activity.reload() }) }}>
                    <textarea rows={3} aria-label="New comment" placeholder="Write a comment…" required maxLength={10000} value={newComment} onChange={(e) => setNewComment(e.target.value)} />
                    <div><button className="primary" disabled={comment.pending}>Comment</button></div>
                  </form>
                )}
                <ErrorNote error={comment.error} />
              </>
            )}
            {tab === 'activity' && (
              <ul className="plain timeline">
                {activity.data?.length === 0 && <li className="muted">No activity yet.</li>}
                {activity.data?.map((a) => (
                  <li key={a.id}><strong>{a.actorName}</strong> {formatActivity(a.kind, a.detail)} <span className="muted">· {dateTime(a.createdAt)}</span></li>
                ))}
              </ul>
            )}
          </Card>
        </div>

        <aside aria-label="Details">
          <Card title="Details">
            <dl className="props" style={{ margin: 0 }}>
              <div><dt>Status</dt><dd>
                <select aria-label="Status" disabled={!canEdit} value={item.status} onChange={(e) => update({ status: e.target.value as ItemStatus })}>{STATUSES.map((s) => <option key={s} value={s}>{STATUS_LABEL[s]}</option>)}</select>
              </dd></div>
              <div><dt>Priority</dt><dd>
                <select aria-label="Priority" disabled={!canEdit} value={item.priority} onChange={(e) => update({ priority: e.target.value as PriorityLevel })}>{PRIORITIES.map((p) => <option key={p}>{p}</option>)}</select>
              </dd></div>
              <div><dt>Type</dt><dd>
                <select aria-label="Type" disabled={!canEdit} value={item.type} onChange={(e) => update({ type: e.target.value as ItemType })}>{ITEM_TYPES.map((t) => <option key={t}>{t}</option>)}</select>
              </dd></div>
              <div><dt>Assignee</dt><dd>
                <select aria-label="Assignee" disabled={!canEdit} value={item.assigneeId ?? ''} onChange={(e) => update(e.target.value ? { assigneeId: e.target.value } : { clearAssignee: true })}>
                  <option value="">Unassigned</option>
                  {members.data?.map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}
                </select>
              </dd></div>
              <div><dt>Due date {late && <span className="badge prio-Urgent">Overdue</span>}</dt><dd>
                <input type="date" aria-label="Due date" disabled={!canEdit} value={item.dueDate ?? ''} onChange={(e) => update(e.target.value ? { dueDate: e.target.value } : { clearDueDate: true })} />
              </dd></div>
            </dl>
            <hr className="divider" />
            <p className="muted">Reported by {detail.data.reporterName ?? 'a former member'}</p>
            <p className="muted">Created {dateTime(item.createdAt)}</p>
            <p className="muted">Updated {dateTime(item.updatedAt)}</p>
          </Card>
        </aside>
      </div>

      {confirm?.kind === 'item' && (
        <ConfirmDialog title="Delete work item" message={<>Delete <strong>{item.key}</strong> and its subtasks? This cannot be undone.</>} confirmLabel="Delete work item" onCancel={() => setConfirm(null)}
          onConfirm={() => { setConfirm(null); void save.run(async () => { await del(`${base}/items/${item.id}`); nav(`/w/${workspace.id}/projects/${item.projectId}`) }) }} />
      )}
      {confirm?.kind === 'comment' && (
        <ConfirmDialog title="Delete comment" message="Delete this comment? This cannot be undone." confirmLabel="Delete comment" onCancel={() => setConfirm(null)}
          onConfirm={() => { const id = confirm.id; setConfirm(null); void comment.run(async () => { await del(`${base}/comments/${id}`); comments.reload() }) }} />
      )}
    </>
  )
}
