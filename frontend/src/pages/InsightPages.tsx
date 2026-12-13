import { useState } from 'react'
import { Link } from 'react-router'
import { get, post } from '../api/client'
import type { CountBy, Dashboard, NotificationList, Project } from '../api/types'
import { STATUS_LABEL, type ItemStatus } from '../api/types'
import { useAction, useLoad } from '../components/hooks'
import { Card, ErrorNote } from '../components/ui'
import { dateTime } from '../components/workFormat'
import { useWorkspace } from './useWorkspace'

function Bars({ rows, label }: { rows: CountBy[]; label: (n: string) => string }) {
  const max = Math.max(1, ...rows.map((r) => r.count))
  return (
    <ul className="plain bars">
      {rows.map((r) => (
        <li key={r.name}>
          <span className="bar-label">{label(r.name)}</span>
          <span className="bar-track"><span className="bar-fill" style={{ width: `${(r.count / max) * 100}%` }} /></span>
          <span className="bar-count">{r.count}</span>
        </li>
      ))}
    </ul>
  )
}

function Stat({ label, value, tone }: { label: string; value: number; tone?: 'warn' }) {
  return (
    <div className={`stat-tile${tone === 'warn' && value > 0 ? ' warn' : ''}`}>
      <p className="stat">{value}</p>
      <p className="muted">{label}</p>
    </div>
  )
}

export function OverviewPage() {
  const { workspace } = useWorkspace()
  const base = `/workspaces/${workspace.id}`
  const [projectId, setProjectId] = useState('')
  const projects = useLoad(() => get<Project[]>(`${base}/projects`), [base])
  const dash = useLoad(() => get<Dashboard>(`${base}/dashboard${projectId ? `?projectId=${projectId}` : ''}`), [base, projectId])
  const d = dash.data
  const peak = Math.max(1, ...(d?.trend.flatMap((t) => [t.created, t.completed]) ?? [1]))
  return (
    <>
      <div className="row">
        <label className="field"><span>Scope</span>
          <select value={projectId} onChange={(e) => setProjectId(e.target.value)}>
            <option value="">All projects</option>
            {projects.data?.map((p) => <option key={p.id} value={p.id}>{p.key} · {p.name}</option>)}
          </select>
        </label>
      </div>
      <ErrorNote error={dash.error} />
      {d && (
        <>
          <div className="grid stats">
            <Stat label="Open" value={d.open} />
            <Stat label="Done" value={d.done} />
            <Stat label="Overdue" value={d.overdue} tone="warn" />
            <Stat label="Due in 7 days" value={d.dueSoon} />
            <Stat label="Unassigned" value={d.unassigned} />
            <Stat label="Completed this week" value={d.completedLast7Days} />
          </div>
          <div className="grid two">
            <Card title="By status"><Bars rows={d.byStatus} label={(n) => STATUS_LABEL[n as ItemStatus] ?? n} /></Card>
            <Card title="Open by priority"><Bars rows={d.openByPriority} label={(n) => n} /></Card>
            <Card title="Open by type"><Bars rows={d.openByType} label={(n) => n} /></Card>
            <Card title="Workload (open items)">
              {d.workload.length === 0 ? <p className="muted">Nothing open.</p> : <Bars rows={d.workload.map((w) => ({ name: w.name, count: w.open }))} label={(n) => n} />}
            </Card>
          </div>
          <Card title="Last 14 days: created and completed">
            <div className="trend" role="img" aria-label="Created and completed items per day">
              {d.trend.map((t) => (
                <div key={t.date} className="trend-day" title={`${t.date}: ${t.created} created, ${t.completed} completed`}>
                  <span className="trend-bar created" style={{ height: `${(t.created / peak) * 100}%` }} />
                  <span className="trend-bar completed" style={{ height: `${(t.completed / peak) * 100}%` }} />
                </div>
              ))}
            </div>
            <p className="muted"><span className="legend created" /> Created <span className="legend completed" /> Completed</p>
          </Card>
          {d.overdueItems.length > 0 && (
            <Card title="Overdue">
              <ul className="plain list">
                {d.overdueItems.map((i) => (
                  <li key={i.id}><Link to={`/w/${workspace.id}/items/${i.id}`}>{i.key}</Link> {i.title} <span className="muted">· due {i.dueDate} · {i.assigneeName ?? 'Unassigned'}</span></li>
                ))}
              </ul>
            </Card>
          )}
        </>
      )}
    </>
  )
}

export function InboxPage() {
  const { workspace, inboxChanged: onChange } = useWorkspace()
  const base = `/workspaces/${workspace.id}`
  const inbox = useLoad(() => get<NotificationList>(`${base}/notifications`), [base])
  const action = useAction()
  const refresh = () => { inbox.reload(); onChange?.() }
  return (
    <Card title="Inbox" actions={<button disabled={!inbox.data?.unread} onClick={() => void action.run(async () => { await post(`${base}/notifications/read-all`); refresh() })}>Mark all as read</button>}>
      <ErrorNote error={inbox.error ?? action.error} />
      {inbox.data?.items.length === 0 && <p className="muted">You are all caught up.</p>}
      <ul className="plain list">
        {inbox.data?.items.map((n) => (
          <li key={n.id} className={n.readAt ? 'read' : 'unread'}>
            <Link to={`/w/${workspace.id}/items/${n.workItemId}`} onClick={() => { if (!n.readAt) void post(`${base}/notifications/${n.id}/read`).then(onChange) }}>{n.message}</Link>
            <div className="muted">{n.actorName ?? 'Someone'} · {dateTime(n.createdAt)}</div>
          </li>
        ))}
      </ul>
    </Card>
  )
}
