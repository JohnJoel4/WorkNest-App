import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { del, get, patch, post, put } from '../api/client'
import {
  atLeast, ITEM_TYPES, PRIORITIES, STATUS_LABEL, STATUSES,
  type ActivityDto, type CommentDto, type ItemStatus, type ItemType, type Member, type PriorityLevel, type WorkItemDetail,
} from '../api/types'
import { useAuth } from '../auth/useAuth'
import { fieldError, useAction, useLoad } from '../components/hooks'
import { Card, ErrorNote, Field } from '../components/ui'
import { StatusBadge } from '../components/work'
import { dateTime, formatActivity } from '../components/workFormat'
import { useWorkspace } from './useWorkspace'

export function ItemPage() {
  const { workspace } = useWorkspace()
  const { user } = useAuth()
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
  const [newComment, setNewComment] = useState('')
  const [subTitle, setSubTitle] = useState('')
  const [editingDesc, setEditingDesc] = useState(false)
  const [desc, setDesc] = useState('')
  const [title, setTitle] = useState<string | null>(null)

  if (detail.error) return <ErrorNote error={detail.error} />
  if (!detail.data) return <p className="muted">Loading…</p>
  const { item, subtasks, parent } = detail.data
  const canEdit = atLeast(workspace.role, 'Member')
  const canDelete = atLeast(workspace.role, 'Admin') || item.reporterId === user?.id
  const update = (body: Record<string, unknown>) =>
    void save.run(async () => { await patch(`${base}/items/${item.id}`, body); detail.reload(); activity.reload() })

  return (
    <>
      <p className="muted">
        <Link to={`/w/${workspace.id}/projects/${item.projectId}`}>← {item.projectKey}</Link>
        {parent && <> / <Link to={`/w/${workspace.id}/items/${parent.id}`}>{parent.key}</Link></>}
      </p>
      <Card>
        <ErrorNote error={save.error && !fieldError(save.error, 'title') ? save.error : null} />
        {canEdit ? (
          <Field label={`${item.key} title`} error={fieldError(save.error, 'title')}>
            <input
              value={title ?? item.title}
              maxLength={200}
              onChange={(e) => setTitle(e.target.value)}
              onBlur={() => { if (title !== null && title !== item.title && title.trim()) update({ title }); setTitle(null) }}
            />
          </Field>
        ) : <h1>{item.key} {item.title}</h1>}
        <div className="row meta">
          <Field label="Status">
            <select aria-label="Status" disabled={!canEdit} value={item.status} onChange={(e) => update({ status: e.target.value as ItemStatus })}>{STATUSES.map((s) => <option key={s} value={s}>{STATUS_LABEL[s]}</option>)}</select>
          </Field>
          <Field label="Priority">
            <select aria-label="Priority" disabled={!canEdit} value={item.priority} onChange={(e) => update({ priority: e.target.value as PriorityLevel })}>{PRIORITIES.map((p) => <option key={p}>{p}</option>)}</select>
          </Field>
          <Field label="Type">
            <select aria-label="Type" disabled={!canEdit} value={item.type} onChange={(e) => update({ type: e.target.value as ItemType })}>{ITEM_TYPES.map((t) => <option key={t}>{t}</option>)}</select>
          </Field>
          <Field label="Assignee">
            <select aria-label="Assignee" disabled={!canEdit} value={item.assigneeId ?? ''} onChange={(e) => update(e.target.value ? { assigneeId: e.target.value } : { clearAssignee: true })}>
              <option value="">Unassigned</option>
              {members.data?.map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}
            </select>
          </Field>
          <Field label="Due date">
            <input type="date" aria-label="Due date" disabled={!canEdit} value={item.dueDate ?? ''} onChange={(e) => update(e.target.value ? { dueDate: e.target.value } : { clearDueDate: true })} />
          </Field>
        </div>
        <p className="muted">Reported by {detail.data.reporterName ?? 'a former member'} · created {dateTime(item.createdAt)} · updated {dateTime(item.updatedAt)}</p>
      </Card>

      <Card title="Description" actions={canEdit && !editingDesc && <button onClick={() => { setDesc(detail.data?.description ?? ''); setEditingDesc(true) }}>Edit</button>}>
        {editingDesc ? (
          <form className="stack" onSubmit={(e) => { e.preventDefault(); update({ description: desc }); setEditingDesc(false) }}>
            <textarea rows={6} value={desc} maxLength={20000} onChange={(e) => setDesc(e.target.value)} aria-label="Description" />
            <div className="row"><button className="primary">Save</button><button type="button" onClick={() => setEditingDesc(false)}>Cancel</button></div>
          </form>
        ) : <p className="prewrap">{detail.data.description ?? <span className="muted">No description.</span>}</p>}
      </Card>

      {!item.parentId && (
        <Card title={`Subtasks${item.subtaskCount ? ` (${item.subtasksDone}/${item.subtaskCount} done)` : ''}`}>
          <ul className="plain list">
            {subtasks.map((s) => (
              <li key={s.id}>
                <input type="checkbox" aria-label={`Mark ${s.key} done`} disabled={!canEdit} checked={s.status === 'Done'} style={{ width: 'auto' }}
                  onChange={(e) => void sub.run(async () => { await patch(`${base}/items/${s.id}`, { status: e.target.checked ? 'Done' : 'Todo' }); detail.reload() })} />{' '}
                <Link to={`/w/${workspace.id}/items/${s.id}`}>{s.key}</Link> {s.title} <StatusBadge status={s.status} />
              </li>
            ))}
          </ul>
          {canEdit && (
            <form className="row" onSubmit={(e) => { e.preventDefault(); void sub.run(async () => { await post(`${base}/projects/${item.projectId}/items`, { type: 'Task', title: subTitle, priority: 'Medium', parentId: item.id }); setSubTitle(''); detail.reload(); activity.reload() }) }}>
              <Field label="Add a subtask"><input required maxLength={200} value={subTitle} onChange={(e) => setSubTitle(e.target.value)} /></Field>
              <button className="primary" disabled={sub.pending}>Add</button>
            </form>
          )}
          <ErrorNote error={sub.error} />
        </Card>
      )}

      <Card title="Comments">
        <ErrorNote error={comments.error} />
        <ul className="plain list">
          {comments.data?.map((c) => (
            <li key={c.id}>
              <strong>{c.authorName}</strong> <span className="muted">{dateTime(c.createdAt)}{c.editedAt ? ' (edited)' : ''}</span>
              <p className="prewrap">{c.body}</p>
              {(c.authorId === user?.id || atLeast(workspace.role, 'Admin')) && atLeast(workspace.role, 'Member') && (
                <>
                  {c.authorId === user?.id && <button className="link" onClick={() => { const b = window.prompt('Edit comment', c.body); if (b?.trim()) void comment.run(async () => { await put(`${base}/comments/${c.id}`, { body: b }); comments.reload() }) }}>Edit</button>}
                  <button className="link" onClick={() => void comment.run(async () => { await del(`${base}/comments/${c.id}`); comments.reload() })}>Delete</button>
                </>
              )}
            </li>
          ))}
        </ul>
        {canEdit && (
          <form className="stack" onSubmit={(e) => { e.preventDefault(); void comment.run(async () => { await post(`${base}/items/${item.id}/comments`, { body: newComment }); setNewComment(''); comments.reload(); activity.reload() }) }}>
            <textarea rows={3} aria-label="New comment" placeholder="Write a comment…" required maxLength={10000} value={newComment} onChange={(e) => setNewComment(e.target.value)} />
            <button className="primary" disabled={comment.pending}>Comment</button>
          </form>
        )}
        <ErrorNote error={comment.error} />
      </Card>

      <Card title="Activity">
        <ul className="plain list">
          {activity.data?.map((a) => (
            <li key={a.id}><strong>{a.actorName}</strong> {formatActivity(a.kind, a.detail)} <span className="muted">· {dateTime(a.createdAt)}</span></li>
          ))}
        </ul>
      </Card>

      {canDelete && (
        <Card title="Danger zone">
          <button className="danger" onClick={() => { if (window.confirm(`Delete ${item.key} and its subtasks?`)) void save.run(async () => { await del(`${base}/items/${item.id}`); nav(`/w/${workspace.id}/projects/${item.projectId}`) }) }}>Delete work item</button>
        </Card>
      )}
    </>
  )
}
