import { Link } from 'react-router'
import { STATUS_LABEL, type ItemStatus, type PriorityLevel, type WorkItem } from '../api/types'
import { Avatar } from './ui'
import { isOverdue } from './workFormat'

export const StatusBadge = ({ status }: { status: ItemStatus }) => <span className={`badge status-${status}`}>{STATUS_LABEL[status]}</span>
export const PriorityBadge = ({ priority }: { priority: PriorityLevel }) => <span className={`badge prio-${priority}`}>{priority}</span>


export function Assignee({ name }: { name: string | null }) {
  return name ? <span className="assignee" style={{ color: 'var(--text)' }}><Avatar name={name} size={24} />{name}</span> : <span className="muted">Unassigned</span>
}

export function ItemRow({ item, workspaceId }: { item: WorkItem; workspaceId: string }) {
  const late = isOverdue(item)
  return (
    <tr>
      <td className="nowrap"><Link to={`/w/${workspaceId}/items/${item.id}`} className="item-key">{item.key}</Link></td>
      <td className="title-cell">
        <Link to={`/w/${workspaceId}/items/${item.id}`} className="plain-link">{item.title}</Link>
        {item.subtaskCount > 0 && <span className="muted"> · {item.subtasksDone}/{item.subtaskCount} subtasks</span>}
      </td>
      <td data-label="Type">{item.type}</td>
      <td data-label="Status"><StatusBadge status={item.status} /></td>
      <td data-label="Priority"><PriorityBadge priority={item.priority} /></td>
      <td data-label="Assignee"><Assignee name={item.assigneeName} /></td>
      <td className="nowrap" data-label="Due">{item.dueDate && <span className={late ? 'error' : undefined} style={late ? { fontWeight: 600 } : undefined}>{item.dueDate}{late ? ' · overdue' : ''}</span>}</td>
    </tr>
  )
}
