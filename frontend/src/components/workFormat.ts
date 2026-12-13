export function formatActivity(kind: string, detail: string | null): string {
  switch (kind) {
    case 'created': return 'created this item'
    case 'status_changed': return `changed status: ${detail}`
    case 'priority_changed': return `changed priority: ${detail}`
    case 'assigned': return detail === 'Unassigned' ? 'removed the assignee' : `assigned to ${detail}`
    case 'retitled': return `renamed: ${detail}`
    case 'commented': return 'added a comment'
    case 'subtask_added': return `added subtask ${detail}`
    default: return kind
  }
}

export const dateTime = (iso: string) => new Date(iso).toLocaleString()

export const isOverdue = (item: { dueDate: string | null; status: string }) =>
  item.status !== 'Done' && !!item.dueDate && item.dueDate < new Date().toISOString().slice(0, 10)
