import './chat.css'
import { useEffect, useRef, useState } from 'react'
import { ArrowDown, ArrowUp, ArrowUpRight, CalendarDays, Lightbulb, PencilLine, Sprout, BookOpen, FileText, Mic, Paperclip, Square, X } from 'lucide-react'
import { WorkspaceWelcome } from '../../shared/ui/WorkspaceWelcome'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { AgentIcon } from '../../shared/ui/AgentIcon'
import { useDictation } from './useDictation'
import { useMessageSpeech } from './useMessageSpeech'
import { MessageItem } from './MessageItem'
import type { useChat } from './useChat'
import type { AvailableAgent } from './types'
import { useGraphProfile } from '../profile/GraphProfile'
import { apiFetch } from '../../shared/apiFetch'

type ChatViewProps = { chat: ReturnType<typeof useChat>; voiceBusy: boolean }

export function ChatView({ chat, voiceBusy }: ChatViewProps) {
  const { mode, conversationId, messages, pending, sendingText, sendingAttachments, streamingText, incompleteText, chatStatus, message, setMessage, maxMessageLength, messageLimitError, retryMessageLimit, selectedAgent, setSelectedAgent, attachments, attachmentStatus, addAttachments, removeAttachment, sendMessage } = chat
  const { user, photoUrl } = useGraphProfile()
  const scrollRef = useRef<HTMLDivElement>(null)
  const followLatest = useRef(true)
  const inputRef = useRef<HTMLTextAreaElement>(null)
  const fileInputRef = useRef<HTMLInputElement>(null)
  const [agents, setAgents] = useState<AvailableAgent[]>([])
  const [agentsLoading, setAgentsLoading] = useState(true)
  const [agentsError, setAgentsError] = useState(false)
  const [caret, setCaret] = useState(0)
  const [mentionDismissed, setMentionDismissed] = useState(false)
  const [activeAgent, setActiveAgent] = useState(0)
  const [showLatest, setShowLatest] = useState(false)
  const mention = !mentionDismissed && !pending ? /(?:^|\s)@([^\s@]*)$/u.exec(message.slice(0, caret)) : null
  const matches = mention ? agents.filter((agent) => (agent.name + ' ' + agent.id).toLocaleLowerCase().includes(mention[1].toLocaleLowerCase())) : []
  const activeIndex = Math.min(activeAgent, Math.max(0, matches.length - 1))
  const dictation = useDictation(setMessage, `${mode}:${conversationId ?? 'new'}`)
  const dictating = dictation.state !== 'idle'
  const speech = useMessageSpeech(`${mode}:${conversationId ?? 'new'}`, voiceBusy || dictating)

  useEffect(() => {
    const controller = new AbortController()
    setAgents([])
    setAgentsLoading(true)
    setAgentsError(false)
    apiFetch(`/api/agents/available?mode=${encodeURIComponent(mode)}`, { signal: controller.signal }).then(async (response) => {
      if (!response.ok) throw new Error('Unable to load agents')
      const items = await response.json() as AvailableAgent[]
      if (!controller.signal.aborted) { setAgents(items); setAgentsLoading(false) }
    }).catch(() => { if (!controller.signal.aborted) { setAgentsError(true); setAgentsLoading(false) } })
    return () => controller.abort()
  }, [mode])

  function selectAgent(agent: AvailableAgent) {
    if (!mention) return
    const at = caret - mention[1].length - 1
    const next = message.slice(0, at) + message.slice(caret)
    setSelectedAgent(agent)
    setMessage(next)
    setMentionDismissed(true)
    setCaret(at)
    requestAnimationFrame(() => {
      inputRef.current?.focus()
      inputRef.current?.setSelectionRange(at, at)
    })
  }

  useEffect(() => { followLatest.current = true; setShowLatest(false) }, [mode, conversationId])
  useEffect(() => { if (sendingText) { followLatest.current = true; setShowLatest(false) } }, [sendingText])

  useEffect(() => {
    const container = scrollRef.current
    if (container && followLatest.current) container.scrollTop = container.scrollHeight
  }, [messages, pending, streamingText, incompleteText])

  useEffect(() => {
    const input = inputRef.current
    if (!input) return
    input.style.height = 'auto'
    input.style.height = `${Math.min(input.scrollHeight, 180)}px`
  }, [message])

  const prompts = mode === 'work' ? [
    { icon: PencilLine, label: 'Draft a message', detail: 'Write a clear, effective message for any situation.', text: 'Help me draft a professional message about ' },
    { icon: Lightbulb, label: 'Explore an idea', detail: 'Turn a thought into a concrete, well-shaped idea.', text: 'Help me think through this business challenge: ' },
    { icon: CalendarDays, label: 'Make a plan', detail: 'Break a goal into clear, actionable steps.', text: 'Help me create an actionable plan for ' },
  ] : [
    { icon: Sprout, label: 'Daily wellbeing tip', detail: 'Take a moment for yourself.', text: 'Please use the daily wellbeing tip tool to give me today’s tip.' },
    ...(user?.city ? [{ icon: BookOpen, label: 'Explore nearby', detail: `Find fresh ideas around ${user.city}.`, text: `Suggest things to do in ${user.city}${user.country ? `, ${user.country}` : ''}.` }] : [{ icon: BookOpen, label: 'Learn something', detail: 'Explore a new topic, skill, or interesting idea.', text: 'Help me understand ' }]),
    { icon: CalendarDays, label: 'Plan my day', detail: 'Organize your time and focus on what matters.', text: 'Help me make a plan for ' },
  ]

  const isEmpty = messages.length === 0 && !pending && !incompleteText

  return (
    <section className={`chat-workspace workspace-reveal ${isEmpty ? 'is-empty' : ''}`} aria-label="Text conversation">
          <div className="chat-scroll" ref={scrollRef} onScroll={(event) => {
            const element = event.currentTarget
            followLatest.current = element.scrollHeight - element.scrollTop - element.clientHeight < 80
            setShowLatest(!followLatest.current)
          }}>
            {isEmpty ? <WorkspaceWelcome mode={mode} givenName={user?.givenName} /> : <div className="messages" aria-label="Conversation messages">
              {messages.map((item) => <MessageItem key={item.id} message={item} userPhotoUrl={photoUrl} userName={user?.displayName} conversationId={conversationId} mode={mode} speechSupported={speech.supported} speechUnavailable={voiceBusy || dictating} playing={speech.playingId === item.id} onSpeak={(text) => speech.toggle(item.id, text)} />)}
              {sendingText && <MessageItem message={{ id: 'pending', role: 'user', text: sendingText, attachments: sendingAttachments }} userPhotoUrl={photoUrl} userName={user?.displayName} conversationId={conversationId} mode={mode} speechSupported={speech.supported} speechUnavailable={false} playing={false} onSpeak={() => {}} />}
              {streamingText && <MessageItem message={{ id: 'streaming', role: 'assistant', text: streamingText }} speechSupported={false} speechUnavailable playing={false} streaming onSpeak={() => {}} />}
              {incompleteText && <><MessageItem message={{ id: 'incomplete', role: 'assistant', text: incompleteText }} speechSupported={speech.supported} speechUnavailable={voiceBusy || dictating} playing={speech.playingId === 'incomplete'} onSpeak={(text) => speech.toggle('incomplete', text)} /><p className="stream-warning" role="status">Incomplete response. Check the conversation before retrying.</p></>}
              {pending && !streamingText && <LoadingState className="thinking" label={chatStatus || 'Working on it…'} />}
              {speech.error && <p className="chat-status" role="status">{speech.error}</p>}
            </div>}
          </div>
          <div className="composer-wrap">
            {showLatest && <Button className="jump-to-latest" onClick={() => { followLatest.current = true; setShowLatest(false); if (scrollRef.current) scrollRef.current.scrollTop = scrollRef.current.scrollHeight }}><ArrowDown size={15} aria-hidden="true" /> Latest messages</Button>}
            {!pending && chatStatus && <p className="chat-status" role="status">{chatStatus}</p>}
            <form className="composer" onSubmit={(event) => { event.preventDefault(); if (!dictating) void sendMessage() }}>
              {selectedAgent && <div className="selected-agent"><AgentIcon name={selectedAgent.icon} size={14} /><span>Talking to <strong>{selectedAgent.name}</strong></span><button type="button" disabled={pending} aria-label={`Remove ${selectedAgent.name} and use automatic routing`} title="Use automatic routing" onClick={() => { setSelectedAgent(null); inputRef.current?.focus() }}><X size={14} aria-hidden="true" /></button></div>}
              <label className="sr-only" htmlFor="message">Message AI Enterprise. Type @ to choose an agent.</label>
              <div className="composer-input">
                {mention && <div className="agent-mentions" id="agent-mention-list" role="listbox" aria-label="Available agents">
                  <div className="agent-mentions-heading">Choose an agent</div>
                  {agentsLoading ? <LoadingState className="mention-loading" label="Loading agents…" /> : agentsError ? <p>Unable to load agents. Reopen Chat to try again.</p> : matches.length === 0 ? <p>No matching agents.</p> : matches.map((agent, index) => <button key={agent.id} id={`agent-option-${index}`} type="button" role="option" aria-selected={index === activeIndex} onMouseDown={(event) => event.preventDefault()} onClick={() => selectAgent(agent)}><AgentIcon name={agent.icon} size={16} /><span><strong>{agent.name}</strong><small>{agent.description}</small></span></button>)}
                </div>}
                <textarea ref={inputRef} id="message" rows={2} disabled={pending} maxLength={maxMessageLength ?? undefined} aria-describedby="message-count" aria-invalid={maxMessageLength !== null && message.length > maxMessageLength} placeholder="Ask a question or type @ to choose an agent..." value={message} aria-autocomplete="list" aria-controls={mention ? 'agent-mention-list' : undefined} aria-activedescendant={mention && matches.length ? `agent-option-${activeIndex}` : undefined} onChange={(event) => { setMessage(event.target.value); setCaret(event.target.selectionStart); setMentionDismissed(false); setActiveAgent(0) }} onSelect={(event) => setCaret(event.currentTarget.selectionStart)} onKeyDown={(event) => {
                  if (event.nativeEvent.isComposing) return
                  if (mention && event.key === 'Escape') { event.preventDefault(); setMentionDismissed(true); return }
                  if (mention && matches.length && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) { event.preventDefault(); setActiveAgent((current) => (current + (event.key === 'ArrowDown' ? 1 : matches.length - 1)) % matches.length); return }
                  if (event.key === 'Enter' && !event.shiftKey) {
                    event.preventDefault()
                    if (mention && matches.length) selectAgent(matches[activeIndex])
                    else if (!dictating) void sendMessage()
                  }
                }} />
              </div>
              {attachments.length > 0 && <ul className="attachment-drafts" aria-label="Attachments to send">{attachments.map((item) => <li key={item.key}><FileText size={16} aria-hidden="true" /><span title={item.file.name}>{item.file.name}<small>{(item.file.size / 1024).toFixed(0)} KB</small></span><button type="button" disabled={pending} aria-label={`Remove ${item.file.name}`} onClick={() => void removeAttachment(item.key)}><X size={14} aria-hidden="true" /></button></li>)}</ul>}
              {dictation.preview && <p className="dictation-preview">{dictation.preview}</p>}
              <div className="composer-bottom">
                <div className="composer-hints"><span>{mode === 'work' ? 'Work mode' : 'Personal mode'} · {selectedAgent ? 'Agent selected' : 'Type @ to choose an agent'}</span><span id="message-count" className={maxMessageLength !== null && message.length > maxMessageLength ? 'character-count is-over-limit' : 'character-count'}>{maxMessageLength === null ? (messageLimitError ? 'Character limit unavailable' : 'Loading character limit…') : `${message.length} / ${maxMessageLength} characters`}</span></div>
                <div className="composer-actions">
                  <input ref={fileInputRef} className="sr-only" type="file" accept=".pdf,.png,.jpg,.jpeg,.webp,.txt,.md,.csv,.json,.log" multiple tabIndex={-1} aria-label="Choose attachments" onChange={(event) => { if (event.currentTarget.files) addAttachments(event.currentTarget.files); event.currentTarget.value = '' }} />
                  <Button variant="ghost" size="icon" aria-label="Add attachments" title="Add up to 3 attachments (5 MB each; text files 1 MB)" disabled={pending || attachments.length >= 3} onClick={() => fileInputRef.current?.click()}><Paperclip aria-hidden="true" size={18} /></Button>
                  <Button variant={dictating ? 'danger' : 'ghost'} size="icon" aria-label={dictating ? 'Stop dictation' : 'Start dictation'} title={voiceBusy && !dictating ? 'End the voice session before dictating' : dictating ? 'Stop dictation' : 'Start dictation'} aria-pressed={dictating} disabled={pending || dictation.state === 'finalizing' || (voiceBusy && !dictating)} onClick={() => dictating ? dictation.stop() : void dictation.start()}>{dictating ? <Square aria-hidden="true" size={16} /> : <Mic aria-hidden="true" size={18} />}</Button>
                  <Button type="submit" variant="primary" size="icon" aria-label="Send message" title="Send message" disabled={(!message.trim() && attachments.length === 0) || pending || dictating || maxMessageLength === null || message.length > maxMessageLength}><ArrowUp aria-hidden="true" size={18} /></Button>
                </div>
              </div>
            </form>
            {messageLimitError && <p className="dictation-status" role="alert">Unable to load the message limit. <button className="retry-limit" type="button" onClick={retryMessageLimit}>Retry</button></p>}
            {maxMessageLength !== null && message.length > maxMessageLength && <p className="dictation-status" role="status">The draft exceeds the character limit. Shorten it before sending.</p>}
            {attachmentStatus && <p className="dictation-status" role="status">{attachmentStatus}</p>}
            {dictation.status && <p className="dictation-status" role="status">{dictation.status}</p>}
          </div>
          {isEmpty && <div className="prompt-grid welcome-prompts">{prompts.map((prompt) => <button type="button" key={prompt.label} onClick={() => { setMessage(prompt.text); inputRef.current?.focus() }}><span className="prompt-icon"><prompt.icon size={23} aria-hidden="true" /></span><ArrowUpRight className="prompt-arrow" aria-hidden="true" size={18} /><strong>{prompt.label}</strong><small>{prompt.detail}</small></button>)}</div>}
          <p className="composer-note">AI can make mistakes. Check important information before using it. <span>Enter to send · Shift + Enter for a new line</span></p>
    </section>
  )
}
