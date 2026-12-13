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
