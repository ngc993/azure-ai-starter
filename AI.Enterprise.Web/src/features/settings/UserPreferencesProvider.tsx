import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react'
import { apiFetch } from '../../shared/apiFetch'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { brandTokens } from '../../shared/ui/brand'
import { parseUserPreferences, type UserPreferenceUpdate, type UserPreferenceValues } from './preferences'

type PreferencesContext = {
  preferences: UserPreferenceValues
  saving: boolean
  error: string
  status: string
  save: (update: UserPreferenceUpdate) => Promise<void>
  retry: () => void
}

const Context = createContext<PreferencesContext | null>(null)

export function UserPreferencesProvider({ children }: { children: ReactNode }) {
  const [preferences, setPreferences] = useState<UserPreferenceValues | null>(null)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [status, setStatus] = useState('')
  const [attempt, setAttempt] = useState(0)
  const savingRef = useRef(false)
  const sequence = useRef(0)
  const retry = useCallback(() => setAttempt((current) => current + 1), [])

  useEffect(() => {
    const controller = new AbortController()
    async function refresh() {
      if (savingRef.current) return
      const request = ++sequence.current
      setLoading(true)
      try {
        const response = await apiFetch('/api/profile/preferences', { signal: controller.signal })
        if (!response.ok) throw new Error('Unable to load preferences.')
        const values = parseUserPreferences(await response.json())
        if (!controller.signal.aborted && request === sequence.current) { setPreferences(values); setError(''); setLoading(false) }
      } catch {
        if (!controller.signal.aborted && request === sequence.current) { setError('Unable to load your saved preferences. Please try again.'); setLoading(false) }
      }
    }
    const onFocus = () => { void refresh() }
    const onVisibilityChange = () => { if (!document.hidden) void refresh() }
    void refresh()
    window.addEventListener('focus', onFocus)
    document.addEventListener('visibilitychange', onVisibilityChange)
    return () => {
      controller.abort()
      window.removeEventListener('focus', onFocus)
      document.removeEventListener('visibilitychange', onVisibilityChange)
    }
  }, [attempt])

  async function save(update: UserPreferenceUpdate) {
    if (savingRef.current) return
    savingRef.current = true
    ++sequence.current // Discard any older background read.
    setSaving(true)
    setError('')
    setStatus('')
    try {
      const response = await apiFetch('/api/profile/preferences', {
        method: 'PATCH', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(update),
      })
      if (!response.ok) throw new Error('Unable to save preferences.')
      const values = parseUserPreferences(await response.json())
      setPreferences(values)
      setStatus('Preferences saved to your account.')
    } catch {
      setError('Unable to confirm this preference was saved. Reload preferences before retrying.')
    } finally { savingRef.current = false; setSaving(false) }
  }

  if (!preferences) return <main className="app-shell authentication-shell" style={brandTokens}>
    <section className="authentication-card" aria-label="User preferences">
      <h1>Your workspace preferences</h1>
      {loading ? <LoadingState variant="panel" label="Loading your preferences…" /> : <><p role="alert">{error}</p><Button onClick={retry}>Retry</Button></>}
    </section>
  </main>

  return <Context.Provider value={{ preferences, saving, error, status, save, retry }}>{children}</Context.Provider>
}

export function useUserPreferences() {
  const context = useContext(Context)
  if (!context) throw new Error('UserPreferencesProvider is required.')
  return context
}
