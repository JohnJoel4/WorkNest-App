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

## Themes
Light and dark palettes are CSS custom properties on `:root` and `:root[data-theme='dark']`; components use tokens only. The toggle (`ThemeToggle`, `theme.ts`) persists the choice in `localStorage` key `wn.theme` and defaults to the system preference. `public/theme-init.js` applies it before first paint (same-origin script, so the CSP is unchanged). Status colours use paired soft/solid tokens that meet WCAG AA contrast in both themes (checked with axe-core).

## Motion
Durations are 150-250ms (`--dur`, `--ease`): page fade-in, card hover lift, dropdown and modal pop, toast slide, notification badge pop, sidebar width transition, theme cross-fade, loading skeletons. `prefers-reduced-motion` disables animations and transitions. No CSS zoom or scale transforms are used for sizing; the base font is 16px with a 90rem content width.

## Board
Cards can be dragged between columns (same status update as the card menu, which remains the keyboard alternative).
