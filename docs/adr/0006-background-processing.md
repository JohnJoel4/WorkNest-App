# ADR 0006: Transactional outbox with in-process worker

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

## Context
Webhook handling, email and notifications must not be lost and must not block requests.

## Decision
Write outgoing work (emails, notifications, billing reconciliation tasks) to an outbox table in the same transaction as the state change. A hosted background service polls and processes it with retries and dead-letter marking. No external queue for the prototype.

## Consequences
- Durable and simple; consistent with database backups.
- Throughput is limited to what polling supports; a queue can replace the worker later behind the same interface.
