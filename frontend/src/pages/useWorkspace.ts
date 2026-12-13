import { useOutletContext } from 'react-router'
import type { Workspace } from '../api/types'

export interface WorkspaceCtx {
  workspace: Workspace
  reloadWorkspace: () => void
  inboxChanged: () => void
}

export const useWorkspace = () => useOutletContext<WorkspaceCtx>()
