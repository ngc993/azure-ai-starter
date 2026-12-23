import { useEffect, useRef, useState } from 'react'
import { Link, Outlet, useBlocker, useLocation, useMatches, useNavigate } from 'react-router'
import { MessageSquare, Mic, Plus, MessageCircle, Search, Trash2, X } from 'lucide-react'
import { ModeToggle } from './shared/ui/ModeToggle'
import { Button } from './shared/ui/Button'
import { LoadingState } from './shared/ui/LoadingState'
import { brandTokens } from './shared/ui/brand'
import { SettingsNavigation } from './features/settings/SettingsTabs'
import { useUserPreferences } from './features/settings/UserPreferencesProvider'
import { useAdminAccess } from './features/profile/useAdminAccess'
import { UserProfile } from './features/profile/UserProfile'
import { useChat } from './features/chat/useChat'
import RealtimeVoice, { type VoiceHandle, type VoiceState } from './features/voice/RealtimeVoice'
import { useConversationHistory } from './shared/useConversationHistory'
import { apiFetch } from './shared/apiFetch'
import type { ConversationDeletionSelection } from './features/settings/conversationDeletion'
import { isWorkspaceView, workspacePaths } from './routing/paths'
import type { WorkspaceContext } from './routing/workspace-context'

function App() {
  const location = useLocation()
  const navigate = useNavigate()
  const routeId = useMatches().at(-1)?.id
  const view = isWorkspaceView(routeId) ? routeId : 'not-found'
  const [settingsHeader, setSettingsHeader] = useState<HTMLDivElement | null>(null)
  const [agentDirty, setAgentDirty] = useState(false)
  const [agentSaving, setAgentSaving] = useState(false)
  const [deletingConversations, setDeletingConversations] = useState(false)
  const [deletionProgress, setDeletionProgress] = useState('')
  const [historySearches, setHistorySearches] = useState<Record<string, string>>({})
  const [transitionPhase, setTransitionPhase] = useState<'idle' | 'leaving' | 'entering'>('idle')
  const { preferences } = useUserPreferences()
  const motion = preferences.motion
  const transitionTimer = useRef<ReturnType<typeof setTimeout> | null>(null)
  const historySearchRef = useRef<HTMLInputElement>(null)
  const admin = useAdminAccess()
  const chat = useChat()
  const { mode, conversations, conversationId, pending, changeMode } = chat
  const voice = useConversationHistory('voice', mode)
  const voiceRef = useRef<VoiceHandle>(null)
  const [voiceState, setVoiceState] = useState<VoiceState>({ mode, id: null, busy: false })
  const voiceBusy = voiceState.mode === mode && voiceState.busy
  const currentVoiceId = voiceState.mode === mode ? voiceState.id : null
  const isVoice = view === 'voice'
  const history = isVoice ? voice.conversations : conversations
  const historyError = isVoice ? voice.error : chat.historyError
  const historyLoading = isVoice ? voice.loading : chat.historyLoading
  const historySearchKey = `${isVoice ? 'voice' : 'text'}:${mode}`
  const historySearch = historySearches[historySearchKey] ?? ''
  const searchTerm = historySearch.trim().toLocaleLowerCase()
  const filteredHistory = searchTerm ? history.filter((item) => item.title.toLocaleLowerCase().includes(searchTerm)) : history

  const blocker = useBlocker(({ currentLocation, nextLocation }) =>
    currentLocation.pathname !== nextLocation.pathname &&
    (deletingConversations || (view === 'admin' && (agentSaving || agentDirty))))

  useEffect(() => {
    if (blocker.state !== 'blocked') return
    if (!deletingConversations && !agentSaving && window.confirm('Discard unsaved changes?')) blocker.proceed()
    else blocker.reset()
  }, [blocker, deletingConversations, agentSaving])

  useEffect(() => {
    if (view === 'admin') return
    setAgentDirty(false)
    setAgentSaving(false)
  }, [view])

  useEffect(() => {
    document.title = `${view === 'chat' ? 'Text' : view === 'voice' ? 'Voice' : view === 'admin' ? 'Admin' : view === 'settings' ? 'Settings' : 'Page not found'} · AI Enterprise`
    // Let keyboard and screen reader users follow navigation without moving focus on initial load.
    if (location.key !== 'default') document.getElementById('workspace-content')?.focus({ preventScroll: true })
  }, [location.key, view])

  useEffect(() => {
    if (!agentDirty && !agentSaving && !deletingConversations && !voiceBusy) return
    const warnBeforeUnload = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', warnBeforeUnload)
    return () => window.removeEventListener('beforeunload', warnBeforeUnload)
  }, [agentDirty, agentSaving, deletingConversations, voiceBusy])

  useEffect(() => {
    if (transitionTimer.current !== null) clearTimeout(transitionTimer.current)
    transitionTimer.current = null
    setTransitionPhase('idle')
    return () => { if (transitionTimer.current !== null) clearTimeout(transitionTimer.current) }
  }, [location.key])

  function cancelTransition() {
    if (transitionTimer.current !== null) clearTimeout(transitionTimer.current)
    transitionTimer.current = null
    setTransitionPhase('idle')
  }

  function transitionTo(update: () => void) {
    if (transitionTimer.current !== null) clearTimeout(transitionTimer.current)
    if (motion === 'reduced' || (motion === 'system' && window.matchMedia('(prefers-reduced-motion: reduce)').matches)) {
      setTransitionPhase('idle')
      update()
      return
    }
    setTransitionPhase('leaving')
    transitionTimer.current = setTimeout(() => {
      update()
      setTransitionPhase('entering')
      transitionTimer.current = setTimeout(() => {
        setTransitionPhase('idle')
        transitionTimer.current = null
      }, 420)
    }, 180)
  }

  function selectMode(next: typeof mode) {
    if (deletingConversations) return
    if (next === mode) { cancelTransition(); return }
    if (pending) return
    if (voiceRef.current && !voiceRef.current.canChangeMode()) return
    transitionTo(() => changeMode(next))
  }

  async function deleteAllConversations(selection: ConversationDeletionSelection) {
    if (deletingConversations || pending || voiceBusy) throw new Error('Wait for the current conversation to finish.')
    if (!selection.modes.length || !selection.kinds.length) throw new Error('Select at least one mode and one conversation type.')
    setDeletingConversations(true)
    setDeletionProgress('Finding your conversations…')
    let deletionStarted = false
    const removed = new Set<string>()
    try {
      const groups = await Promise.all(selection.modes.flatMap((conversationMode) =>
        selection.kinds.map(async (kind) => {
          const base = kind === 'voice' ? '/api/conversations/voice' : '/api/conversations'
          const response = await apiFetch(`${base}?mode=${conversationMode}`)
          if (!response.ok) throw new Error('Unable to load the selected conversations. Nothing was deleted.')
          const items: unknown = await response.json()
          if (!Array.isArray(items) || items.some((item: unknown) => !item || typeof item !== 'object' || typeof (item as { id?: unknown }).id !== 'string'))
            throw new Error('Unable to load the selected conversations. Nothing was deleted.')
          return (items as { id: string }[]).map((item) => ({ id: item.id, kind, mode: conversationMode, url: `${base}/${encodeURIComponent(item.id)}?mode=${conversationMode}` }))
        })))
      const targets = groups.flat()
      let deleted = 0
      let failed = 0
      deletionStarted = true
      for (const [index, target] of targets.entries()) {
        setDeletionProgress(`Deleting conversation ${index + 1} of ${targets.length}…`)
        try {
          const response = await apiFetch(target.url, { method: 'DELETE' })
          if (!response.ok && response.status !== 404) throw new Error('Delete failed')
          deleted++
          removed.add(`${target.kind}:${target.mode}:${target.id}`)
        } catch { failed++ }
      }
      return { deleted, failed }
    } finally {
      if (deletionStarted) {
        if (selection.kinds.includes('text')) {
          if (chat.conversationId && removed.has(`text:${mode}:${chat.conversationId}`)) chat.resetAfterHistoryDeletion()
          else chat.refreshHistory()
        }
        if (selection.kinds.includes('voice')) {
          if (currentVoiceId && removed.has(`voice:${mode}:${currentVoiceId}`)) voiceRef.current?.resetAfterHistoryDeletion()
          voice.refresh()
        }
      }
      setDeletionProgress('')
      setDeletingConversations(false)
    }
  }
  return (
    <main className="app-shell" data-mode={view === 'chat' || view === 'voice' ? mode : undefined} data-transition={transitionPhase} data-motion={motion} style={brandTokens}>
      <aside className="sidebar">
        <div className="app-brand"><span aria-hidden="true">✳</span><div><h1>AI Enterprise</h1><p>YOUR AI WORKSPACE</p></div></div>
        <nav className="navigation" aria-label="Main navigation">
          <div className="conversation-panel">
            <div className="conversation-switch" role="group" aria-label="Conversation type" data-active={view === 'chat' ? 'text' : view === 'voice' ? 'voice' : 'none'}>
              <span className="conversation-switch-indicator" aria-hidden="true" />
              <Link to={workspacePaths.chat} aria-disabled={deletingConversations || undefined} tabIndex={deletingConversations ? -1 : undefined} aria-current={view === 'chat' ? 'page' : undefined} onClick={(event) => { if (deletingConversations) event.preventDefault(); else cancelTransition() }}><MessageSquare aria-hidden="true" size={16} /> Text</Link>
              <Link to={workspacePaths.voice} aria-disabled={deletingConversations || undefined} tabIndex={deletingConversations ? -1 : undefined} aria-current={view === 'voice' ? 'page' : undefined} onClick={(event) => { if (deletingConversations) event.preventDefault(); else cancelTransition() }}><Mic aria-hidden="true" size={16} /> Voice</Link>
            </div>
            <Button className="new-chat" variant="primary" disabled={deletingConversations || pending || transitionPhase === 'leaving' || (isVoice && voiceBusy)} onClick={() => { if (isVoice) voiceRef.current?.newConversation(); else if (view === 'chat') chat.newConversation(); else void navigate(workspacePaths.chat, { state: { newConversation: true } }) }}><Plus aria-hidden="true" size={17} /> New conversation</Button>
          </div>
        </nav>
        {(view === 'settings' || view === 'admin') && <SettingsNavigation value={view} showAdmin={admin.state === 'allowed'} disabled={deletingConversations} />}
        {(view === 'chat' || view === 'voice') && <>
        <div className="history-heading"><span>{isVoice ? 'VOICE CONVERSATIONS' : 'RECENT CONVERSATIONS'}</span><span>{searchTerm ? `${filteredHistory.length} / ${history.length}` : history.length}</span></div>
        <div className="history-search" role="search">
          <Search size={16} aria-hidden="true" />
          <input ref={historySearchRef} type="search" value={historySearch} aria-label="Search conversation titles" aria-controls="history-list" placeholder="Search conversations" onChange={(event) => setHistorySearches((current) => ({ ...current, [historySearchKey]: event.target.value }))} />
          {historySearch && <button type="button" aria-label="Clear conversation search" title="Clear search" onClick={() => { setHistorySearches((current) => ({ ...current, [historySearchKey]: '' })); historySearchRef.current?.focus() }}><X size={15} aria-hidden="true" /></button>}
        </div>
        <div key={historySearchKey} className="history-list history-reveal" id="history-list" aria-label={isVoice ? 'Voice conversations' : 'Recent conversations'}>
          {historyLoading && <LoadingState className="history-loading" label={history.length ? 'Refreshing conversations…' : 'Loading conversations…'} />}
          {!historyLoading && history.length === 0 && <p>{historyError ? 'History unavailable' : 'No conversations yet'}</p>}
          {history.length > 0 && filteredHistory.length === 0 && <p role="status">No matching conversations.</p>}
          {filteredHistory.map((item) => <button key={item.id} type="button" disabled={pending || (isVoice && voiceBusy)} className={(isVoice ? currentVoiceId === item.id : conversationId === item.id && view === 'chat') ? 'selected' : ''} onClick={() => { if (isVoice) voiceRef.current?.openConversation(item.id); else void chat.openConversation(item.id) }} title={item.title}><MessageCircle aria-hidden="true" size={16} /><span>{item.title}</span></button>)}
        </div>
        {historyError && <p className="history-error" role="status">{historyError}</p>}
        </>}
        <UserProfile settingsActive={view === 'settings' || view === 'admin'} navigationDisabled={deletingConversations} />
      </aside>
      <div className="workspace">
        <header className="topbar">
          <div className="topbar-title"><div className="breadcrumb-row"><div ref={setSettingsHeader} /><span className="breadcrumb">WORKSPACE / {view === 'admin' ? <>SETTINGS / <b>ADMIN</b></> : <b>{view === 'settings' ? 'SETTINGS' : view === 'voice' ? 'VOICE' : view === 'chat' ? 'TEXT' : 'PAGE NOT FOUND'}</b>}</span></div></div>
          <div className="topbar-actions">
            {(view === 'chat' || view === 'voice') && <ModeToggle value={mode} disabled={pending || voiceBusy} onChange={selectMode} />}
            {view === 'chat' && conversationId && <Button variant="ghost" disabled={pending} onClick={() => void chat.deleteConversation()}><Trash2 aria-hidden="true" size={15} /> Delete</Button>}
          </div>
        </header>
        <div className="workspace-content" id="workspace-content" tabIndex={-1}>
        <Outlet context={{ chat, voiceBusy, admin, settingsHeader, onAgentDirtyChange: setAgentDirty, onAgentSavingChange: setAgentSaving, deletingConversations, deletionProgress, onDeleteConversations: deleteAllConversations } satisfies WorkspaceContext} />
        <div key={`voice:${mode}`} className="secondary-view workspace-reveal" hidden={view !== 'voice'}><RealtimeVoice ref={voiceRef} mode={mode} updateHistory={voice.update} onStateChange={setVoiceState} /></div>
        </div>
      </div>
    </main>
  )
}

export default App
