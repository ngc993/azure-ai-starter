import { useEffect, useState, type FormEvent } from 'react'
import RealtimeVoice from './RealtimeVoice'

type Mode = 'work' | 'personal'

type Agent = {
  id: string
  name: string
  description: string
  systemPrompt: string
  deploymentName: string
  kind: string
  enabled: boolean
  useGreetingMiddleware: boolean
  useMcpTools: boolean
}

type Conversation = { id: string; title: string; createdAt: number }
type ChatMessage = { id: string; role: 'user' | 'assistant'; text: string }

async function ensureSuccess(response: Response) {
  if (response.ok) return
  if (response.status === 429) {
    const retryAfter = response.headers.get('Retry-After')
    throw new Error(`Azure Foundry is rate limited.${retryAfter ? ` Try again in ${retryAfter} seconds.` : ' Try again later.'} If this continues, check the deployment quota.`)
  }
  throw new Error(`HTTP ${response.status}`)
}

function App() {
  const [message, setMessage] = useState('')
  const [mode, setMode] = useState<Mode>('work')
  const [conversations, setConversations] = useState<Conversation[]>([])
  const [conversationId, setConversationId] = useState<string | null>(null)
  const [messages, setMessages] = useState<ChatMessage[]>([])
  const [chatStatus, setChatStatus] = useState('')
  const [pending, setPending] = useState(false)
  const [view, setView] = useState<'chat' | 'agents'>('chat')
  const [agents, setAgents] = useState<Agent[]>([])
  const [agent, setAgent] = useState<Agent | null>(null)
  const [status, setStatus] = useState('')
  const [saving, setSaving] = useState(false)

  async function loadMessages(id: string) {
    const response = await fetch(`/api/conversations/${encodeURIComponent(id)}/messages?mode=${mode}`)
    await ensureSuccess(response)
    setMessages(await response.json() as ChatMessage[])
  }

  useEffect(() => {
    let cancelled = false
    fetch(`/api/conversations?mode=${mode}`).then(async (response) => {
      await ensureSuccess(response)
      const items = await response.json() as Conversation[]
      if (!cancelled) setConversations(items)
    }).catch((error: unknown) => { if (!cancelled) setChatStatus(`Error loading conversations: ${String(error)}`) })
    return () => { cancelled = true }
  }, [mode])

  function changeMode(next: Mode) {
    if (pending || mode === next) return
    setMode(next)
    setConversationId(null)
    setConversations([])
    setMessages([])
    setMessage('')
    setChatStatus('')
  }

  async function openConversation(id: string) {
    setPending(true)
    setChatStatus('Loading conversation...')
    try {
      await loadMessages(id)
      setConversationId(id)
      setChatStatus('')
    } catch (error) {
      setChatStatus(`Error loading conversation: ${String(error)}`)
    } finally {
      setPending(false)
    }
  }

  async function deleteConversation() {
    if (!conversationId || pending) return
    const id = conversationId
    const title = conversations.find((item) => item.id === id)?.title ?? 'this conversation'
    if (!window.confirm(`Delete "${title}"? This removes the conversation from Azure Foundry.`)) return
    setPending(true)
    setChatStatus('Deleting conversation...')
    try {
      const response = await fetch(`/api/conversations/${encodeURIComponent(id)}?mode=${mode}`, { method: 'DELETE' })
      await ensureSuccess(response)
      setConversations((current) => current.filter((item) => item.id !== id))
      setConversationId(null)
      setMessages([])
      setChatStatus('Conversation deleted.')
    } catch (error) {
      setChatStatus(`Error deleting conversation: ${String(error)}`)
    } finally {
      setPending(false)
    }
  }

  async function sendMessage() {
    const text = message.trim()
    if (!text || pending) return
    setPending(true)
    setChatStatus('Sending...')
    let id = conversationId
    try {
      if (!id) {
        const created = await fetch('/api/conversations', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ title: text, mode }),
        })
        await ensureSuccess(created)
        const conversation: Conversation = await created.json()
        id = conversation.id
        setConversationId(id)
        setConversations((current) => [conversation, ...current])
      }
      const response = await fetch('/api/text', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ message: text, conversationId: id, mode }),
      })
      await ensureSuccess(response)
      const data: { agentName: string } = await response.json()
      setMessage('')
      await loadMessages(id)
      setChatStatus(`Handled by: ${data.agentName}`)
    } catch (error) {
      if (id) {
        try { await loadMessages(id) } catch { /* Keep the last visible messages. */ }
      }
      setChatStatus(`Error sending message: ${String(error)}. Check the conversation before retrying.`)
    } finally {
      setPending(false)
    }
  }
  async function openAgents() {
    setView('agents')
    setStatus('Loading...')
    try {
      const response = await fetch('/api/agents')
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: Agent[] = await response.json()
      setAgents(data)
      setAgent(data[0] ?? null)
      setStatus(data.length ? '' : 'No agents found.')
    } catch (error) {
      setAgent(null)
      setStatus(`Error: ${String(error)}`)
    }
  }

  async function saveAgent(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!agent) return
    setSaving(true)
    setStatus('Saving...')
    try {
      const response = await fetch(`/api/agents/${encodeURIComponent(agent.id)}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(agent),
      })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      setAgents((current) => current.map((item) => item.id === agent.id ? agent : item))
      setStatus('Agent settings saved.')
    } catch (error) {
      setStatus(`Error: ${String(error)}`)
    } finally {
      setSaving(false)
    }
  }

  return (
    <main>
      <div className="app-brand"><span aria-hidden="true">✳</span><div><h1>AI Enterprise</h1><p>YOUR AI WORKSPACE</p></div></div>
      <nav aria-label="Main navigation">
        <button type="button" aria-current={view === 'chat' ? 'page' : undefined} onClick={() => setView('chat')}>Conversation</button>
        <button type="button" aria-current={view === 'agents' ? 'page' : undefined} onClick={openAgents}>Agents</button>
      </nav>
      {view === 'chat' ? (
        <section>
          <div className="mode-selector" role="group" aria-label="Conversation mode">
            <button type="button" disabled={pending} aria-pressed={mode === 'work'} onClick={() => changeMode('work')}>Work</button>
            <button type="button" disabled={pending} aria-pressed={mode === 'personal'} onClick={() => changeMode('personal')}>Personal</button>
          </div>
          <p className="mode-description">{mode === 'work' ? 'Work conversations can use company tools.' : 'Personal conversations can use model knowledge, internet search, and a daily wellbeing tip.'}</p>
          <RealtimeVoice key={mode} mode={mode} />
          <section className="text-chat" aria-label="Text conversations">
            <div className="text-chat-heading">
              <h2>Text conversations</h2>
              <button type="button" disabled={pending} onClick={() => { setConversationId(null); setMessages([]); setChatStatus('') }}>New conversation</button>
            </div>
            <label htmlFor="conversation-picker">Past conversations</label>
            <select id="conversation-picker" disabled={pending} value={conversationId ?? ''} onChange={(event) => {
              if (event.target.value) void openConversation(event.target.value)
              else { setConversationId(null); setMessages([]); setChatStatus('') }
            }}>
              <option value="">New conversation</option>
              {conversations.map((item) => <option key={item.id} value={item.id}>{item.title}</option>)}
            </select>
            <button type="button" disabled={!conversationId || pending} onClick={deleteConversation}>Delete conversation</button>
            <div className="conversation-list" aria-label="Text conversation messages">
              {messages.length === 0 && <p className="conversation-empty">Start a conversation or select one from the list.</p>}
              {messages.map((item) => <div className={`conversation-entry ${item.role}`} key={item.id}>
                <div className="entry-avatar">{item.role === 'user' ? 'YOU' : 'AI'}</div>
                <div><strong>{item.role === 'user' ? 'You' : 'Assistant'}</strong><p>{item.text}</p></div>
              </div>)}
            </div>
            {mode === 'personal' && <button className="suggestion" type="button" onClick={() => setMessage('Please use the daily wellbeing tip tool to give me today’s tip.')}>Try a daily wellbeing tip</button>}
            <label htmlFor="message">Message</label>
            <textarea id="message" value={message} onChange={(event) => setMessage(event.target.value)} />
            <button type="button" disabled={!message.trim() || pending} onClick={sendMessage}>Send</button>
            <p aria-live="polite">{chatStatus}</p>
          </section>
        </section>
      ) : (
        <section>
          <h2>Agent settings</h2>
          <p aria-live="polite">{status}</p>
          {agent && (
            <form onSubmit={saveAgent}>
              <label htmlFor="agent">Agent</label>
              <select id="agent" value={agent.id} onChange={(event) => {
                setAgent(agents.find((item) => item.id === event.target.value) ?? null)
                setStatus('')
              }}>
                {agents.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
              </select>
              <label htmlFor="agent-name">Name</label>
              <input id="agent-name" required value={agent.name} onChange={(event) => setAgent({ ...agent, name: event.target.value })} />
              <p>Type: {agent.kind}</p>
              <label htmlFor="agent-description">Description</label>
              <textarea id="agent-description" required value={agent.description} onChange={(event) => setAgent({ ...agent, description: event.target.value })} />
              <label htmlFor="system-prompt">System prompt</label>
              <textarea id="system-prompt" required value={agent.systemPrompt} onChange={(event) => setAgent({ ...agent, systemPrompt: event.target.value })} />
              <label htmlFor="deployment">Model deployment</label>
              <input id="deployment" required value={agent.deploymentName} onChange={(event) => setAgent({ ...agent, deploymentName: event.target.value })} />
              <p>Use the name of a deployment available in the Foundry project.</p>
              <label className="checkbox"><input type="checkbox" checked={agent.enabled} onChange={(event) => setAgent({ ...agent, enabled: event.target.checked })} /> Enabled</label>
              <label className="checkbox"><input type="checkbox" checked={agent.useGreetingMiddleware} onChange={(event) => setAgent({ ...agent, useGreetingMiddleware: event.target.checked })} /> Answer greetings locally</label>
              <label className="checkbox"><input type="checkbox" disabled={agent.kind === 'router'} checked={agent.useMcpTools} onChange={(event) => setAgent({ ...agent, useMcpTools: event.target.checked })} /> Enable MCP tools</label>
              <button type="submit" disabled={saving}>Save settings</button>
            </form>
          )}
        </section>
      )}
    </main>
  )
}

export default App

