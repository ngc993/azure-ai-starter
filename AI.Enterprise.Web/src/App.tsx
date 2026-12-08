import { useState, type FormEvent } from 'react'
import RealtimeVoice from './RealtimeVoice'

type Mode = 'work' | 'personal'
type ChatEntry = { role: 'user' | 'assistant'; text: string }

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

function App() {
  const [message, setMessage] = useState('')
  const [mode, setMode] = useState<Mode>('work')
  const [conversations, setConversations] = useState<Record<Mode, ChatEntry[]>>({ work: [], personal: [] })
  const [pending, setPending] = useState(false)
  const [chatErrors, setChatErrors] = useState<Record<Mode, string>>({ work: '', personal: '' })
  const [view, setView] = useState<'chat' | 'agents'>('chat')
  const [agents, setAgents] = useState<Agent[]>([])
  const [agent, setAgent] = useState<Agent | null>(null)
  const [status, setStatus] = useState('')
  const [saving, setSaving] = useState(false)

  async function sendMessage() {
    const text = message.trim()
    if (!text || pending) return
    const selectedMode = mode
    const history = conversations[selectedMode].slice(-50)
    setMessage('')
    setChatErrors((current) => ({ ...current, [selectedMode]: '' }))
    setConversations((current) => ({ ...current, [selectedMode]: [...current[selectedMode], { role: 'user', text }] }))
    setPending(true)
    try {
      const response = await fetch('/api/text', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ message: text, mode: selectedMode, history }),
      })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: { message: string } = await response.json()
      setConversations((current) => ({ ...current, [selectedMode]: [...current[selectedMode], { role: 'assistant', text: data.message }] }))
    } catch (error) {
      setChatErrors((current) => ({ ...current, [selectedMode]: `Unable to send the message: ${String(error)}` }))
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
            <button type="button" aria-pressed={mode === 'work'} onClick={() => { if (mode !== 'work') setMessage(''); setMode('work') }}>Work</button>
            <button type="button" aria-pressed={mode === 'personal'} onClick={() => { if (mode !== 'personal') setMessage(''); setMode('personal') }}>Personal</button>
          </div>
          <p className="mode-description">{mode === 'work' ? 'Work conversations can use company tools.' : 'Personal conversations can use model knowledge, internet search, and a daily wellbeing tip.'}</p>
          <RealtimeVoice key={mode} mode={mode} />
          <details className="text-chat" open>
          <summary>Text conversation</summary>
          <div className="conversation-list" aria-label={`${mode} text conversation`}>
            {conversations[mode].length === 0 ? <p className="conversation-empty">Start a {mode} conversation below.</p> : conversations[mode].map((entry, index) => <div className={`conversation-entry ${entry.role}`} key={index}><div><strong>{entry.role === 'user' ? 'You' : 'Assistant'}</strong><p>{entry.text}</p></div></div>)}
          </div>
          {mode === 'personal' && <button className="suggestion" type="button" onClick={() => setMessage('Please use the daily wellbeing tip tool to give me today’s tip.')}>Try a daily wellbeing tip</button>}
          <label htmlFor="message">Message</label>
          <textarea id="message" value={message} onChange={(event) => setMessage(event.target.value)} />
          <button type="button" disabled={!message.trim() || pending} onClick={() => void sendMessage()}>Send</button>
          <p aria-live="polite">{chatErrors[mode] || (pending ? 'Waiting for a response...' : '')}</p>
          </details>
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
