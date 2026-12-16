import { useEffect, useState, type FormEvent } from 'react'
import { NumberField } from '@adobe/react-spectrum'
import { MessageSquareText, Save } from 'lucide-react'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { notifyChatSettingsChanged } from '../../shared/chatSettings'

type Props = {
  adminFetch: (url: string, init?: RequestInit) => Promise<Response>
  onDirtyChange: (dirty: boolean) => void
  onSavingChange: (saving: boolean) => void
}

async function readLimit(response: Response) {
  if (!response.ok) throw new Error(response.status === 403 ? 'Administrator access is required.' : 'Unable to load or save chat settings. Please try again.')
  const data = await response.json() as { maxMessageLength?: unknown }
  if (typeof data.maxMessageLength !== 'number' || !Number.isInteger(data.maxMessageLength) || data.maxMessageLength < 64 || data.maxMessageLength > 100000)
    throw new Error('The server returned an invalid character limit.')
  return data.maxMessageLength
}

export function AdminChatSettings({ adminFetch, onDirtyChange, onSavingChange }: Props) {
  const [value, setValue] = useState(4000)
  const [savedValue, setSavedValue] = useState<number | null>(null)
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [saving, setSaving] = useState(false)
  const [status, setStatus] = useState('')
  const [saveError, setSaveError] = useState(false)
  const valid = Number.isInteger(value) && value >= 64 && value <= 100000
  const dirty = savedValue !== null && value !== savedValue

  useEffect(() => {
    const controller = new AbortController()
    setLoading(true)
    setLoadError('')
    adminFetch('/api/admin/settings/chat', { signal: controller.signal }).then(readLimit).then((limit) => {
      if (!controller.signal.aborted) { setValue(limit); setSavedValue(limit); setLoading(false) }
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) { setLoadError(error instanceof Error ? error.message : 'Unable to load chat settings.'); setLoading(false) }
    })
    return () => controller.abort()
  }, [adminFetch, attempt])
  useEffect(() => { onDirtyChange(dirty) }, [dirty, onDirtyChange])
  useEffect(() => { onSavingChange(saving) }, [saving, onSavingChange])
  useEffect(() => () => { onDirtyChange(false); onSavingChange(false) }, [onDirtyChange, onSavingChange])

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!valid || !dirty || saving) return
    setSaving(true)
    setStatus('')
    setSaveError(false)
    try {
      const response = await adminFetch('/api/admin/settings/chat', {
        method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ maxMessageLength: value }),
      })
      if (response.status === 400) throw new Error('Enter a whole number between 64 and 100000.')
      const limit = await readLimit(response)
      setValue(limit)
      setSavedValue(limit)
      setStatus('Saved. The new limit applies to new messages immediately.')
      notifyChatSettingsChanged()
    } catch (error) {
      setSaveError(true)
      setStatus(error instanceof Error ? error.message : 'Unable to save chat settings.')
    } finally { setSaving(false) }
  }

  return <section className="admin-chat-settings" aria-labelledby="admin-chat-title">
    <div className="agents-heading"><div><h3 id="admin-chat-title">Chat</h3><p>Configure message limits for this environment.</p></div></div>
    {loading ? <LoadingState variant="panel" label="Loading chat settings…" /> : loadError ? <div className="deployment-notice" role="alert"><span>{loadError}</span><Button onClick={() => setAttempt((current) => current + 1)}>Retry</Button></div> : <form onSubmit={save} aria-busy={saving}>
      <div className="settings-section">
        <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><MessageSquareText size={17} /></span><div><h3>Message length</h3><p>Applies to Text chat in Work and Personal. Attachments are excluded.</p></div></div>
        <NumberField label="Maximum characters per message" description="Whole number from 64 to 100000. Existing drafts are kept when the limit changes." value={value}
          onChange={(next) => { setValue(next); setStatus('') }} minValue={64} maxValue={100000} step={1} isRequired isDisabled={saving}
          formatOptions={{ useGrouping: false, maximumFractionDigits: 0 }} validationState={valid ? undefined : 'invalid'} errorMessage="Enter a whole number between 64 and 100000." width="100%" />
      </div>
      <div className="settings-actions"><span role="status">{saving ? 'Saving…' : dirty ? 'You have unsaved changes.' : 'Applies immediately. No restart required.'}</span><Button type="submit" variant="primary" disabled={saving || !valid || !dirty}><Save size={16} aria-hidden="true" />{saving ? 'Saving…' : 'Save chat settings'}</Button></div>
      {status && <p className="admin-chat-feedback" role={saveError ? 'alert' : 'status'}>{status}</p>}
    </form>}
  </section>
}
