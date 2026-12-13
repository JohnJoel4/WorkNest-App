import { useSearchParams } from 'react-router'
import { get, post } from '../api/client'
import type { BillingStatus, PlanInfo, PlanName } from '../api/types'
import { useAction, useLoad } from '../components/hooks'
import { Card, ErrorNote, Loading, Notice, PageHeader } from '../components/ui'
import { useWorkspace } from './useWorkspace'

const money = (cents: number, currency: string) => new Intl.NumberFormat('en-US', { style: 'currency', currency: currency.toUpperCase() }).format(cents / 100)
const limit = (n: number | null) => (n === null ? 'Unlimited' : String(n))

const STATUS_TEXT: Record<BillingStatus['status'], string> = {
  None: 'No subscription',
  Incomplete: 'Waiting for payment',
  Trialing: 'Trial',
  Active: 'Active',
  PastDue: 'Payment failed — update your payment method to keep paid features',
  Canceled: 'Canceled',
}

function Meter({ label, used, max }: { label: string; used: number; max: number | null }) {
  const pct = max === null ? 0 : Math.min(100, (used / Math.max(1, max)) * 100)
  return (
    <div className="stack">
      <p className="meter-head"><strong>{label}</strong> <span className="muted">{used} of {limit(max)}</span></p>
      {max !== null && (
        <span className="bar-track" role="progressbar" aria-label={`${label} used`} aria-valuemin={0} aria-valuemax={max} aria-valuenow={used}>
          <span className="bar-fill" style={{ width: `${pct}%`, background: pct >= 100 ? 'var(--danger)' : undefined }} />
        </span>
      )}
    </div>
  )
}

export function BillingPage() {
  const { workspace } = useWorkspace()
  const base = `/workspaces/${workspace.id}/billing`
  const [params, setParams] = useSearchParams()
  const status = useLoad(() => get<BillingStatus>(base), [base])
  const action = useAction()
  const isOwner = workspace.role === 'Owner'
  const s = status.data
  const checkout = params.get('checkout')

  const go = (path: string, body?: unknown) =>
    action.run(async () => {
      const { url } = await post<{ url: string }>(`${base}/${path}`, body)
      window.location.assign(url)
    })

  const simulate = (plan: PlanName, st: string) =>
    action.run(async () => {
      await post(`${base}/simulate`, { plan, status: st })
      status.reload()
    })

  return (
    <>
      <PageHeader title="Billing" description="Your plan, what you are using, and what each plan includes." />
      {checkout === 'success' && (
        <Notice tone="success">
          Thanks! Your payment is being confirmed — your plan updates as soon as Stripe reports it.{' '}
          <button className="link" onClick={() => { setParams({}); status.reload() }}>Refresh</button>
        </Notice>
      )}
      {checkout === 'cancelled' && <Notice>Checkout was cancelled. Nothing was charged.</Notice>}
      <ErrorNote error={status.error ?? action.error} />
      {!s && !status.error && <Loading />}
      {s && (
        <>
          <Card
            title={`Plan: ${s.plan}`}
            actions={isOwner && s.hasCustomer && s.stripeConfigured ? <button disabled={action.pending} onClick={() => void go('portal')}>Manage billing</button> : undefined}
          >
            <p>{STATUS_TEXT[s.status]}</p>
            {s.status === 'PastDue' && <div className="banner error" role="alert">The last payment failed. Paid limits stay in place while Stripe retries.</div>}
            {s.currentPeriodEnd && s.status !== 'Canceled' && (
              <p className="muted">{s.cancelAtPeriodEnd ? 'Ends' : 'Renews'} on {new Date(s.currentPeriodEnd).toLocaleDateString()}</p>
            )}
            {s.effectivePlan !== s.plan && <p className="muted">Currently using {s.effectivePlan} limits.</p>}
          </Card>

          <Card title="Usage">
            <div className="grid">
              <Meter label="Members and invitations" used={s.usage.seats} max={s.limits.seats} />
              <Meter label="Active projects" used={s.usage.projects} max={s.limits.projects} />
              <Meter label="Work items" used={s.usage.workItems} max={s.limits.workItems} />
            </div>
          </Card>

          <Card title="Plans">
            <div className="grid">
              {s.plans.map((p) => (
                <PlanCard key={p.plan} p={p} current={p.plan === s.effectivePlan} canBuy={isOwner && s.effectivePlan === 'Free'} pending={action.pending} onBuy={() => void go('checkout', { plan: p.plan })} />
              ))}
            </div>
            {!isOwner && <p className="muted">Only the workspace owner can change the plan.</p>}
            {isOwner && !s.stripeConfigured && <p className="muted">Online checkout is not configured in this environment (test mode only).</p>}
            {isOwner && s.effectivePlan !== 'Free' && <p className="muted">To change or cancel your plan, use Manage billing.</p>}
            <p className="muted">Prices are Stripe test-mode placeholders. No real payments are taken.</p>
          </Card>

          {import.meta.env.DEV && isOwner && !s.stripeConfigured && (
            <Card title="Development simulator">
              <p className="muted">Sends synthetic subscription events through the same handler the Stripe webhook uses.</p>
              <div className="row">
                <button disabled={action.pending} onClick={() => void simulate('Pro', 'Active')}>Simulate Pro</button>
                <button disabled={action.pending} onClick={() => void simulate('Business', 'Active')}>Simulate Business</button>
                <button disabled={action.pending} onClick={() => void simulate('Pro', 'PastDue')}>Simulate failed payment</button>
                <button disabled={action.pending} onClick={() => void simulate('Pro', 'Canceled')}>Simulate cancellation</button>
              </div>
            </Card>
          )}
        </>
      )}
    </>
  )
}

function PlanCard({ p, current, canBuy, pending, onBuy }: { p: PlanInfo; current: boolean; canBuy: boolean; pending: boolean; onBuy: () => void }) {
  return (
    <section className={`card plan-card${current ? ' current' : ''}`} aria-label={`${p.plan} plan`}>
      <h3>{p.plan}{current && <> <span className="badge plain">Current</span></>}</h3>
      <p className="stat">{p.unitAmountCents === 0 ? 'Free' : <>{money(p.unitAmountCents, p.currency)}<small className="muted"> / seat / month</small></>}</p>
      <ul className="plain">
        <li>{limit(p.seats)} members</li>
        <li>{limit(p.projects)} active projects</li>
        <li>{limit(p.workItems)} work items</li>
      </ul>
      {canBuy && p.plan !== 'Free' && <button className="primary" disabled={pending || !p.purchasable} onClick={onBuy}>Upgrade to {p.plan}</button>}
    </section>
  )
}
