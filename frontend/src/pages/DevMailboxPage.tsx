import { useState } from 'react'
import { get } from '../api/client'
import type { DevEmail } from '../api/types'
import { useLoad } from '../components/hooks'
import { Link } from 'react-router'
import { Card, EmptyState, ErrorNote, PageHeader } from '../components/ui'

/** Development only: shows emails captured instead of sent (the API route exists only in Development). */
export function DevMailboxPage() {
  const [to, setTo] = useState('')
  const { data, error, reload } = useLoad(() => get<DevEmail[]>(`/dev/mailbox${to ? `?to=${encodeURIComponent(to)}` : ''}`), [to])
  return (
    <main className="bare-page">
      <p><Link to="/">← Back to WorkNest</Link></p>
      <PageHeader title="Development mailbox" badge={<span className="dev-pill">Dev only</span>} actions={<button onClick={reload}>Refresh</button>} />
      <Card>
        <p className="muted">Emails are captured here instead of being sent. This page works only against a Development API.</p>
        <input placeholder="Filter by recipient" value={to} onChange={(e) => setTo(e.target.value.trim().toLowerCase())} />
        <ErrorNote error={error} />
        <ul className="plain">
          {data?.map((m) => (
            <li key={m.id} className="mail">
              <strong>{m.subject}</strong> <span className="muted">to {m.to}</span>
              <pre>{m.body}</pre>
            </li>
          ))}
        </ul>
        {data?.length === 0 && <EmptyState icon="mail" title="No messages">Emails such as invitations and confirmations show up here.</EmptyState>}
      </Card>
    </main>
  )
}
