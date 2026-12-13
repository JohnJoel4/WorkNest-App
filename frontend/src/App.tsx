import { BrowserRouter, Link, Navigate, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router'
import { AuthProvider } from './auth/AuthContext'
import { useAuth } from './auth/useAuth'
import { AcceptInvitationPage, ProfilePage } from './pages/AccountPages'
import { ConfirmEmailPage, ForgotPasswordPage, LoginPage, RegisterPage, ResetPasswordPage } from './pages/AuthPages'
import { ItemPage } from './pages/ItemPage'
import { ProjectPage, ProjectsPage, WorkSearchPage } from './pages/ProjectPages'
import { DevMailboxPage } from './pages/DevMailboxPage'
import { BillingPage } from './pages/BillingPage'
import { InboxPage, OverviewPage } from './pages/InsightPages'
import {
  MembersPage,
  TeamsPage,
  WorkspaceLayout,
  WorkspaceSettingsPage,
  WorkspacesPage,
} from './pages/WorkspacePages'

function RequireAuth() {
  const { user, loading } = useAuth()
  const location = useLocation()
  if (loading) return <main className="page"><p className="muted">Loading…</p></main>
  if (!user) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />
  return (
    <>
      <TopBar />
      <Outlet />
    </>
  )
}

function TopBar() {
  const { user, logout } = useAuth()
  const nav = useNavigate()
  return (
    <header className="topbar">
      <Link to="/" className="brand">WorkNest</Link>
      <nav>
        <Link to="/profile">{user?.displayName}</Link>
        <button className="link" onClick={() => void logout().then(() => nav('/login'))}>Sign out</button>
      </nav>
    </header>
  )
}

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/confirm-email" element={<ConfirmEmailPage />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      {import.meta.env.DEV && <Route path="/dev/mailbox" element={<DevMailboxPage />} />}
      <Route element={<RequireAuth />}>
        <Route index element={<WorkspacesPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="invitations/accept" element={<AcceptInvitationPage />} />
        <Route path="w/:workspaceId" element={<WorkspaceLayout />}>
          <Route index element={<OverviewPage />} />
          <Route path="inbox" element={<InboxPage />} />
          <Route path="projects" element={<ProjectsPage />} />
          <Route path="projects/:projectId" element={<ProjectPage />} />
          <Route path="items/:itemId" element={<ItemPage />} />
          <Route path="work" element={<WorkSearchPage />} />
          <Route path="mine" element={<WorkSearchPage mine />} />
          <Route path="members" element={<MembersPage />} />
          <Route path="teams" element={<TeamsPage />} />
          <Route path="billing" element={<BillingPage />} />
          <Route path="settings" element={<WorkspaceSettingsPage />} />
        </Route>
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}

export default function App() {
  return (
    <BrowserRouter>
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </BrowserRouter>
  )
}
