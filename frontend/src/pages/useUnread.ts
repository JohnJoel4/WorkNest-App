import { useEffect, useState } from 'react'
import { get } from '../api/client'
import type { NotificationList } from '../api/types'

/** Unread count for the navigation badge; refreshes periodically and when the inbox changes. */
export function useUnread(workspaceId: string, refreshKey = 0) {
  const [unread, setUnread] = useState(0)
  useEffect(() => {
    let live = true
    const load = () => get<NotificationList>(`/workspaces/${workspaceId}/notifications?unread=true`).then((r) => live && setUnread(r.unread)).catch(() => undefined)
    void load()
    const timer = window.setInterval(load, 30000)
    return () => { live = false; window.clearInterval(timer) }
  }, [workspaceId, refreshKey])
  return unread
}
