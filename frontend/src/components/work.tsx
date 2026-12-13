import { Link } from 'react-router'
import { STATUS_LABEL, type ItemStatus, type PriorityLevel, type WorkItem } from '../api/types'

export const StatusBadge = ({ status }: { status: ItemStatus }) => <span className={`badge status-${status}`}>{STATUS_LABEL[status]}</span>
export const PriorityBadge = ({ priority }: { priority: PriorityLevel }) => <span className={`badge prio-${priority}`}>{priority}</span>

export function ItemRow({ item, workspaceId, showProject = false }: { item: WorkItem; workspaceId: string; showProject?: boolean }) {
  return (
    <tr>
      <td className="nowrap"><Link to={`/w/${workspaceId}/items/${item.id}`}>{item.key}</Link></td>
      <td>
        <Link to={`/w/${workspaceId}/items/${item.id}`} className="plain-link">{item.title}</Link>
        {item.subtaskCount > 0 && <span className="muted"> · {item.subtasksDone}/{item.subtaskCount} subtasks</span>}
      </td>
      <td>{item.type}</td>
      <td><StatusBadge status={item.status} /></td>
      <td><PriorityBadge priority={item.priority} /></td>
      <td>{item.assigneeName ?? <span className="muted">Unassigned</span>}</td>
      <td className="nowrap">{item.dueDate ?? ''}</td>
      {showProject && <td />}
    </tr>
  )
}

