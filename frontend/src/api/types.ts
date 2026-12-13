export type Role = 'Guest' | 'Member' | 'Admin' | 'Owner'
export const ROLES: Role[] = ['Guest', 'Member', 'Admin', 'Owner']
const RANK: Record<Role, number> = { Guest: 0, Member: 1, Admin: 2, Owner: 3 }
export const atLeast = (role: Role, min: Role) => RANK[role] >= RANK[min]
/** Mirrors the server rule (the server stays authoritative): owners manage all, admins manage below admin. */
export const canManage = (actor: Role, target: Role) => actor === 'Owner' || (actor === 'Admin' && RANK[target] < RANK.Admin)

export interface User { id: string; email: string; displayName: string; jobTitle: string | null }
export interface Workspace { id: string; name: string; slug: string; role: Role; createdAt: string }
export interface Member { userId: string; email: string; displayName: string; role: Role; joinedAt: string }
export interface Invitation { id: string; email: string; role: Role; createdAt: string; expiresAt: string }
export interface Team { id: string; name: string; description: string | null; memberIds: string[]; createdAt: string }
export interface InvitationPreview { workspaceName: string; email: string; role: Role }
export interface DevEmail { id: string; to: string; subject: string; body: string; createdAt: string }

export type ItemType = 'Task' | 'Bug' | 'Story'
export type ItemStatus = 'Todo' | 'InProgress' | 'InReview' | 'Done'
export type PriorityLevel = 'Low' | 'Medium' | 'High' | 'Urgent'
export const ITEM_TYPES: ItemType[] = ['Task', 'Bug', 'Story']
export const STATUSES: ItemStatus[] = ['Todo', 'InProgress', 'InReview', 'Done']
export const PRIORITIES: PriorityLevel[] = ['Low', 'Medium', 'High', 'Urgent']
export const STATUS_LABEL: Record<ItemStatus, string> = { Todo: 'To do', InProgress: 'In progress', InReview: 'In review', Done: 'Done' }

export interface Project { id: string; key: string; name: string; description: string | null; status: 'Active' | 'Archived'; openItems: number; totalItems: number; createdAt: string }
export interface WorkItem {
  id: string; projectId: string; projectKey: string; number: number; key: string; type: ItemType; title: string
  status: ItemStatus; priority: PriorityLevel; assigneeId: string | null; assigneeName: string | null; reporterId: string
  parentId: string | null; dueDate: string | null; subtaskCount: number; subtasksDone: number; createdAt: string; updatedAt: string
}
export interface WorkItemDetail { item: WorkItem; description: string | null; reporterName: string | null; parent: WorkItem | null; subtasks: WorkItem[] }
export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }
export interface CommentDto { id: string; workItemId: string; authorId: string; authorName: string; body: string; createdAt: string; editedAt: string | null }
export interface ActivityDto { id: string; workItemId: string; itemKey: string; actorId: string; actorName: string; kind: string; detail: string | null; createdAt: string }

export interface CountBy { name: string; count: number }
export interface Dashboard {
  open: number; done: number; overdue: number; dueSoon: number; unassigned: number; completedLast7Days: number
  byStatus: CountBy[]; openByPriority: CountBy[]; openByType: CountBy[]
  workload: { userId: string | null; name: string; open: number }[]
  trend: { date: string; created: number; completed: number }[]
  overdueItems: { id: string; key: string; title: string; dueDate: string; assigneeName: string | null }[]
}
export interface NotificationDto { id: string; kind: string; message: string; workItemId: string; itemKey: string; actorName: string | null; createdAt: string; readAt: string | null }
export interface NotificationList { items: NotificationDto[]; unread: number }

export type PlanName = 'Free' | 'Pro' | 'Business'
export type SubscriptionStatus = 'None' | 'Incomplete' | 'Trialing' | 'Active' | 'PastDue' | 'Canceled'
export interface PlanInfo { plan: PlanName; seats: number | null; projects: number | null; workItems: number | null; unitAmountCents: number; currency: string; purchasable: boolean }
export interface BillingStatus {
  plan: PlanName; effectivePlan: PlanName; status: SubscriptionStatus; cancelAtPeriodEnd: boolean; currentPeriodEnd: string | null
  usage: { seats: number; projects: number; workItems: number }; limits: PlanInfo; plans: PlanInfo[]; stripeConfigured: boolean; hasCustomer: boolean
}
