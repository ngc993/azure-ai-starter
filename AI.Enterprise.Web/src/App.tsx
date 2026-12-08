import { useState } from 'react'

type Api = 'text' | 'voice'

function App() {
  const [message, setMessage] = useState('')
  const [results, setResults] = useState<Record<Api, string>>({ text: '', voice: '' })
  const [pending, setPending] = useState<Api | null>(null)

  async function sendMessage(api: Api) {
    if (!message.trim()) return
    setPending(api)
    setResults((current) => ({ ...current, [api]: 'Attendere...' }))
    try {
      const response = await fetch(`/api/${api}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ message }),
      })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: { message: string } = await response.json()
      setResults((current) => ({ ...current, [api]: data.message }))
    } catch (error) {
      setResults((current) => ({ ...current, [api]: `Errore: ${String(error)}` }))
    } finally {
      setPending(null)
    }
  }

  return (
    <main>
      <h1>AI Enterprise</h1>
      <label htmlFor="message">Messaggio</label>
      <textarea id="message" value={message} onChange={(event) => setMessage(event.target.value)} />
      {(['text', 'voice'] as const).map((api) => (
        <section key={api}>
          <button type="button" disabled={!message.trim() || pending !== null} onClick={() => sendMessage(api)}>
            Invia a {api} API
          </button>
          <p aria-live="polite">{results[api]}</p>
        </section>
      ))}
    </main>
  )
}

export default App
