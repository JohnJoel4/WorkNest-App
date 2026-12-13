import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation } from 'react-router'
import { AuthProvider } from './auth/AuthContext'
import { AppShell } from './components/AppShell'
import { ToastProvider } from './components/toast'
import { Loading } from './components/ui'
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
  if (loading) return <main className="bare-page"><Loading /></main>
  if (!user) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />
  return <Outlet />
}

/** Frame for pages that are not inside a workspace (workspace list, profile, invitations). */
function GlobalLayout() {
  return <AppShell><Outlet /></AppShell>
}

export function AppRoutes() {
  return (
    <ToastProvider>
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/confirm-email" element={<ConfirmEmailPage />} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      {import.meta.env.DEV && <Route path="/dev/mailbox" element={<DevMailboxPage />} />}
      <Route element={<RequireAuth />}>
        <Route element={<GlobalLayout />}>
          <Route index element={<WorkspacesPage />} />
          <Route path="profile" element={<ProfilePage />} />
          <Route path="invitations/accept" element={<AcceptInvitationPage />} />
        </Route>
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
    </ToastProvider>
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
