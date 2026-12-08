import { useState, type FormEvent } from 'react'

type Api = 'text' | 'voice'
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
  const [results, setResults] = useState<Record<Api, string>>({ text: '', voice: '' })
  const [pending, setPending] = useState<Api | null>(null)
  const [view, setView] = useState<'chat' | 'agents'>('chat')
  const [agents, setAgents] = useState<Agent[]>([])
  const [agent, setAgent] = useState<Agent | null>(null)
  const [status, setStatus] = useState('')
  const [saving, setSaving] = useState(false)

  async function sendMessage(api: Api) {
    if (!message.trim()) return
    setPending(api)
    setResults((current) => ({ ...current, [api]: 'Please wait...' }))
    try {
      const response = await fetch(`/api/${api}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ message }),
      })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: { message: string; agentName: string } = await response.json()
      setResults((current) => ({ ...current, [api]: `${data.message}\n\nHandled by: ${data.agentName}` }))
    } catch (error) {
      setResults((current) => ({ ...current, [api]: `Error: ${String(error)}` }))
    } finally {
      setPending(null)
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
      <h1>AI Enterprise</h1>
      <nav aria-label="Main navigation">
        <button type="button" onClick={() => setView('chat')}>Chat</button>
        <button type="button" onClick={openAgents}>Agents</button>
      </nav>
      {view === 'chat' ? (
        <section>
          <label htmlFor="message">Message</label>
          <textarea id="message" value={message} onChange={(event) => setMessage(event.target.value)} />
          {(['text', 'voice'] as const).map((api) => (
            <section key={api}>
              <button type="button" disabled={!message.trim() || pending !== null} onClick={() => sendMessage(api)}>
                Send to {api} API
              </button>
              <p aria-live="polite">{results[api]}</p>
            </section>
          ))}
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
