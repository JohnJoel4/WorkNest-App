# UI design system

Frontend-only layer in `frontend/src`; no UI library. Light theme only.

## Tokens (`index.css`)
Primary `#0A66C2`, text `#191919`, page `#F3F6F8`, card `#FFFFFF`, secondary text `#666666`, border `#DCE6F1`, accent `#E8F3FF`. Blue is reserved for primary actions, active navigation, links and selected states. System font stack (the CSP allows no external assets).

## Layout
`components/AppShell.tsx`: collapsible left sidebar (state kept in `localStorage` key `wn.sidebar`), icon rail below 1024px, off-canvas drawer below 768px, top bar with workspace crumbs, inbox bell and account menu. Admin-only destinations (Billing, Settings) are hidden for lower roles; the server remains authoritative.

## Components (`components/ui.tsx`, `Icon.tsx`, `toast.tsx`, `work.tsx`)
`PageHeader`, `Card`, `Field`, `ErrorNote`, `Notice`, `EmptyState`, `Loading`, `Avatar`, `Hint` (tooltip), `Menu` (keyboard accessible dropdown), `Modal` and `ConfirmDialog` (focus trap, Escape), `Segmented`, `Tabs`, toasts, `StatusBadge`, `PriorityBadge`, inline SVG `Icon`.

## Responsive behaviour
Tables collapse to labelled cards on narrow screens (`.stack-table`, `data-label`); the board scrolls horizontally; forms stack.

## Dashboard data
Upcoming deadlines and recent activity are derived in the browser from existing endpoints (`/items?sort=due` and per-project `/activity`); no API changes.
