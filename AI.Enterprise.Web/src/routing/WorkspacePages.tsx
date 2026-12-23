import { useEffect, useRef } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import { AgentSettings } from '../features/agents/AgentSettings'
import { ChatView } from '../features/chat/ChatView'
import { SettingsPage } from '../features/settings/SettingsPage'
import { LoadingState } from '../shared/ui/LoadingState'
import { workspacePaths } from './paths'
import { useWorkspace } from './workspace-context'

export function ChatPage() {
  const { chat, voiceBusy } = useWorkspace()
  const location = useLocation()
  const navigate = useNavigate()
  const handledNavigation = useRef<string | null>(null)
  const newConversation = (location.state as { newConversation?: boolean } | null)?.newConversation

  useEffect(() => {
    if (!newConversation || handledNavigation.current === location.key) return
    handledNavigation.current = location.key
    chat.newConversation()
    void navigate(workspacePaths.chat, { replace: true, state: null })
  }, [chat, location.key, newConversation, navigate])

  return <ChatView key={`chat:${chat.mode}`} chat={chat} voiceBusy={voiceBusy} />
}

export function PreferencesPage() {
  const { admin, deletingConversations, deletionProgress, chat, voiceBusy, onDeleteConversations } = useWorkspace()
  return <SettingsPage accessState={admin.state} onAuthorize={() => void admin.authorize()} onRetry={() => void admin.refresh()} deletingConversations={deletingConversations} deletionProgress={deletionProgress} deletionUnavailable={chat.pending || voiceBusy} onDeleteConversations={onDeleteConversations} />
}

export function AdminPage() {
  const { admin, settingsHeader, onAgentDirtyChange, onAgentSavingChange } = useWorkspace()
  if (admin.state === 'checking') return <section className="settings-view"><LoadingState label="Checking administrator access…" /></section>
  if (admin.state !== 'allowed') return (
    <section className="settings-view route-notice" aria-labelledby="admin-access-title">
      <h2 id="admin-access-title">Administrator access required</h2>
      <p>You do not currently have access to agent administration. Open settings to review your access or try again.</p>
      <Link to={workspacePaths.settings} className="ui-button ui-button--secondary">Open settings</Link>
    </section>
  )
  return <section className="settings-view" aria-label="Agent administration"><AgentSettings headerSlot={settingsHeader} adminFetch={admin.adminFetch} onDirtyChange={onAgentDirtyChange} onSavingChange={onAgentSavingChange} /></section>
}

export function NotFoundPage() {
  return (
    <section className="secondary-view route-notice" aria-labelledby="not-found-title">
      <h2 id="not-found-title">Page not found</h2>
      <p>This address does not match a page in your workspace.</p>
      <Link to={workspacePaths.chat} className="ui-button ui-button--primary">Back to chat</Link>
    </section>
  )
}
