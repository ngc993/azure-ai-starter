import { useState } from 'react'

type Api = 'text' | 'voice'

function App() {
  const [results, setResults] = useState<Record<Api, string>>({ text: '', voice: '' })

  async function checkApi(api: Api) {
    setResults((current) => ({ ...current, [api]: 'Verifica in corso...' }))
    try {
      const response = await fetch(`/api/${api}`)
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: { message: string } = await response.json()
      setResults((current) => ({ ...current, [api]: data.message }))
    } catch (error) {
      setResults((current) => ({ ...current, [api]: `Errore: ${String(error)}` }))
    }
  }

  return (
    <main>
      <h1>AI Enterprise</h1>
      {(['text', 'voice'] as const).map((api) => (
        <section key={api}>
          <button onClick={() => checkApi(api)}>Verifica {api} API</button>
          <p aria-live="polite">{results[api]}</p>
        </section>
      ))}
    </main>
  )
}

export default App
