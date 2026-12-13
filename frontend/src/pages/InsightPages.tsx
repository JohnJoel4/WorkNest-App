import { useState } from 'react'
import { Link } from 'react-router'
import { get, post } from '../api/client'
import type { ActivityDto, CountBy, Dashboard, NotificationList, Paged, Project, WorkItem } from '../api/types'
import { STATUS_LABEL, STATUSES, type ItemStatus } from '../api/types'
import { useAction, useLoad } from '../components/hooks'
import { Icon, type IconName } from '../components/Icon'
import { Avatar, Card, EmptyState, ErrorNote, Hint, Loading, PageHeader } from '../components/ui'
import { dateTime, formatActivity } from '../components/workFormat'
import { useWorkspace } from './useWorkspace'

function Bars({ rows, label, className }: { rows: CountBy[]; label: (n: string) => string; className?: string }) {
  const max = Math.max(1, ...rows.map((r) => r.count))
  return (
    <ul className={`plain bars ${className ?? ''}`}>
      {rows.map((r) => (
        <li key={r.name}>
          <span className="bar-label">{label(r.name)}</span>
          <span className="bar-track"><span className={`bar-fill bar-${r.name}`} style={{ width: `${(r.count / max) * 100}%` }} /></span>
          <span className="bar-count">{r.count}</span>
        </li>
      ))}
    </ul>
  )
}

function Kpi({ label, value, icon, tone, hint }: { label: string; value: number; icon: IconName; tone?: 'warn' | 'ok'; hint: string }) {
  return (
    <div className={`kpi${tone === 'warn' && value > 0 ? ' warn' : ''}${tone === 'ok' ? ' ok' : ''}`}>
      <span className="kpi-icon"><Icon name={icon} size={20} /></span>
      <div>
        <p className="stat">{value}</p>
        <p className="muted">{label} <Hint text={hint} /></p>
      </div>
    </div>
  )
}

const today = () => new Date().toISOString().slice(0, 10)
const shortDate = (d: string) => new Date(`${d}T00:00:00`).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })

function Upcoming({ workspaceId, projectId }: { workspaceId: string; projectId: string }) {
  const q = `status=Todo,InProgress,InReview&sort=due&dir=asc&pageSize=100${projectId ? `&projectId=${projectId}` : ''}`
  const { data } = useLoad(() => get<Paged<WorkItem>>(`/workspaces/${workspaceId}/items?${q}`).catch(() => null), [workspaceId, q])
  const t = today()
  const rows = (data?.items ?? []).filter((i) => i.dueDate && i.dueDate >= t).slice(0, 6)
  return (
    <Card title="Upcoming deadlines" description="Open work due soonest.">
      {!data ? <Loading /> : rows.length === 0 ? <EmptyState icon="calendar" title="No upcoming deadlines">Set a due date on a work item and it will show up here.</EmptyState> : (
        <ul className="plain list">
          {rows.map((i) => (
            <li key={i.id} className="deadline">
              <span><Link to={`/w/${workspaceId}/items/${i.id}`}><strong>{i.key}</strong> {i.title}</Link></span>
              <span className="when">{shortDate(i.dueDate!)}</span>
            </li>
          ))}
        </ul>
      )}
    </Card>
  )
}

function RecentActivity({ workspaceId, projects, projectId }: { workspaceId: string; projects: Project[] | null; projectId: string }) {
  const ids = (projectId ? [projectId] : (projects ?? []).filter((p) => p.status === 'Active').slice(0, 4).map((p) => p.id))
  const key = ids.join(',')
  const { data } = useLoad(async () => {
    if (!projects) return null
    const lists = await Promise.all(ids.map((id) => get<ActivityDto[]>(`/workspaces/${workspaceId}/projects/${id}/activity`).catch(() => [] as ActivityDto[])))
    return lists.flat().sort((a, b) => b.createdAt.localeCompare(a.createdAt)).slice(0, 8)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [workspaceId, key, projects === null])
  return (
    <Card title="Recent activity" description="The latest changes across your projects.">
      {!data ? <Loading /> : data.length === 0 ? <EmptyState icon="clock" title="No activity yet">Changes to work items will appear here.</EmptyState> : (
        <ul className="plain list feed">
          {data.map((a) => (
            <li key={a.id}>
              <Avatar name={a.actorName} size={26} />
              <div className="what">
                <div><strong>{a.actorName}</strong> {formatActivity(a.kind, a.detail)}</div>
                <div className="when"><Link to={`/w/${workspaceId}/items/${a.workItemId}`}>{a.itemKey}</Link> · {dateTime(a.createdAt)}</div>
              </div>
            </li>
          ))}
        </ul>
      )}
    </Card>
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
  const total = d ? d.byStatus.reduce((n, r) => n + r.count, 0) : 0
  const countOf = (s: ItemStatus) => d?.byStatus.find((r) => r.name === s)?.count ?? 0
  return (
    <>
      <PageHeader
        title="Overview"
        description={`How work is going in ${workspace.name}. Numbers update as your team works.`}
        actions={
          <label className="inline-field"><span>Show</span>
            <select aria-label="Scope" value={projectId} onChange={(e) => setProjectId(e.target.value)}>
              <option value="">All projects</option>
              {projects.data?.map((p) => <option key={p.id} value={p.id}>{p.key} · {p.name}</option>)}
            </select>
          </label>
        }
      />
      <ErrorNote error={dash.error} />
      {!d && !dash.error && <Loading />}
      {d && (
        <>
          <div className="grid stats">
            <Kpi label="Open" value={d.open} icon="list" hint="Work that is not done yet." />
            <Kpi label="Done" value={d.done} icon="check" tone="ok" hint="Work that has been completed." />
            <Kpi label="Overdue" value={d.overdue} icon="alert" tone="warn" hint="Open work past its due date." />
            <Kpi label="Due in 7 days" value={d.dueSoon} icon="calendar" hint="Open work due within the next week." />
            <Kpi label="Unassigned" value={d.unassigned} icon="user" hint="Open work nobody owns yet." />
            <Kpi label="Completed this week" value={d.completedLast7Days} icon="spark" tone="ok" hint="Work finished in the last 7 days." />
          </div>

          <div className="grid two">
            <Card title="Work by status" description="Where all work items are right now.">
              {total === 0 ? <EmptyState icon="list" title="No work yet">Create a project and add work items to see the breakdown.</EmptyState> : (
                <>
                  <div className="stackbar" role="img" aria-label={STATUSES.map((s) => `${STATUS_LABEL[s]} ${countOf(s)}`).join(', ')}>
                    {STATUSES.map((s) => countOf(s) > 0 && <span key={s} className={`seg-${s}`} style={{ width: `${(countOf(s) / total) * 100}%` }} />)}
                  </div>
                  <ul className="plain legend-list">
                    {STATUSES.map((s) => (
                      <li key={s}><span><span className={`dot seg-${s}`} />{STATUS_LABEL[s]}</span><strong>{countOf(s)}</strong></li>
                    ))}
                  </ul>
                </>
              )}
            </Card>
            <Card title="Open work by priority" description="How urgent the remaining work is.">
              <Bars className="prio-bars" rows={d.openByPriority} label={(n) => n} />
              {d.openByPriority.every((r) => r.count === 0) && <p className="muted">Nothing open.</p>}
            </Card>
            <Card title="Team workload" description="Open items per person.">
              {d.workload.length === 0 ? <EmptyState icon="team" title="Nothing open">Assign work to teammates to see who has capacity.</EmptyState> : (
                <ul className="plain bars">
                  {d.workload.map((w) => {
                    const max = Math.max(1, ...d.workload.map((x) => x.open))
                    return (
                      <li key={w.userId ?? 'none'}>
                        <span className="bar-label"><Avatar name={w.name} size={22} />{w.name}</span>
                        <span className="bar-track"><span className="bar-fill" style={{ width: `${(w.open / max) * 100}%` }} /></span>
                        <span className="bar-count">{w.open}</span>
                      </li>
                    )
                  })}
                </ul>
              )}
            </Card>
            <Card title="Open work by type">
              <Bars rows={d.openByType} label={(n) => n} />
              {d.openByType.every((r) => r.count === 0) && <p className="muted">Nothing open.</p>}
            </Card>
          </div>

          <div className="grid two">
            <Upcoming workspaceId={workspace.id} projectId={projectId} />
            <Card title="Overdue" description="Open work past its due date.">
              {d.overdueItems.length === 0 ? <EmptyState icon="check" title="Nothing is overdue">Great, the team is on schedule.</EmptyState> : (
                <ul className="plain list">
                  {d.overdueItems.map((i) => (
                    <li key={i.id} className="deadline">
                      <span><Link to={`/w/${workspace.id}/items/${i.id}`}><strong>{i.key}</strong> {i.title}</Link> <span className="muted">· {i.assigneeName ?? 'Unassigned'}</span></span>
                      <span className="when late">Due {shortDate(i.dueDate)}</span>
                    </li>
                  ))}
                </ul>
              )}
            </Card>
          </div>

          <div className="grid two">
            <RecentActivity workspaceId={workspace.id} projects={projects.data ?? null} projectId={projectId} />
            <Card title="Last 14 days" description="Work created and completed each day.">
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
          </div>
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
    <>
      <PageHeader
        title="Inbox"
        description="Updates about work you own or follow: assignments, comments and status changes."
        actions={<button disabled={!inbox.data?.unread} onClick={() => void action.run(async () => { await post(`${base}/notifications/read-all`); refresh() })}>Mark all as read</button>}
      />
      <ErrorNote error={inbox.error ?? action.error} />
      {!inbox.data && !inbox.error && <Loading />}
      {inbox.data && (
        <Card flush>
          {inbox.data.items.length === 0 ? (
            <EmptyState icon="inbox" title="You are all caught up">New notifications will appear here.</EmptyState>
          ) : (
            <ul className="plain list inbox-list">
              {inbox.data.items.map((n) => (
                <li key={n.id} className={n.readAt ? 'read' : 'unread'}>
                  <span className="unread-dot" aria-hidden style={{ visibility: n.readAt ? 'hidden' : 'visible' }} />
                  <div>
                    <Link className="notif-msg" to={`/w/${workspace.id}/items/${n.workItemId}`} onClick={() => { if (!n.readAt) void post(`${base}/notifications/${n.id}/read`).then(onChange) }}>{n.message}</Link>
                    <div className="muted">{n.actorName ?? 'Someone'} · {dateTime(n.createdAt)}</div>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </Card>
      )}
    </>
  )
}
