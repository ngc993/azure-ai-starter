import { useOutletContext } from 'react-router'
import type { useChat } from '../features/chat/useChat'
import type { useAdminAccess } from '../features/profile/useAdminAccess'
import type { ConversationDeletionSelection } from '../features/settings/conversationDeletion'

export type WorkspaceContext = {
  chat: ReturnType<typeof useChat>
  voiceBusy: boolean
  admin: ReturnType<typeof useAdminAccess>
  settingsHeader: HTMLDivElement | null
  onAgentDirtyChange: (dirty: boolean) => void
  onAgentSavingChange: (saving: boolean) => void
  deletingConversations: boolean
  deletionProgress: string
  onDeleteConversations: (selection: ConversationDeletionSelection) => Promise<{ deleted: number; failed: number }>
}

export function useWorkspace() {
  return useOutletContext<WorkspaceContext>()
}
