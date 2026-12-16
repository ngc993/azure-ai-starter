import { useEffect, useRef, useState } from 'react'
import { Trash2, X } from 'lucide-react'
import { Checkbox } from '@adobe/react-spectrum'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import type { Mode } from '../../shared/types'
import type { ConversationDeletionSelection, ConversationKind } from './conversationDeletion'

type Props = { busy: boolean; progress: string; unavailable: boolean; onDelete: (selection: ConversationDeletionSelection) => Promise<{ deleted: number; failed: number }> }

export function DeleteConversations({ busy, progress, unavailable, onDelete }: Props) {
  const [open, setOpen] = useState(false)
  const [result, setResult] = useState('')
  const [error, setError] = useState('')
  const [modes, setModes] = useState<Mode[]>([])
  const [kinds, setKinds] = useState<ConversationKind[]>([])
  const dialogRef = useRef<HTMLDialogElement>(null)
  const submitting = useRef(false)

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return
    if (open && !dialog.open) dialog.showModal()
    else if (!open && dialog.open) dialog.close()
  }, [open])

  async function confirmDeletion(selection: ConversationDeletionSelection) {
    if (submitting.current) return
    submitting.current = true
    setError('')
    try {
      const { deleted, failed } = await onDelete(selection)
      setResult(failed ? `${deleted} conversations removed. ${failed} could not be removed; try again.` : deleted ? `${deleted} conversations removed.` : 'No saved conversations to delete.')
      setOpen(false)
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Unable to delete conversations. Please try again.')
    } finally { submitting.current = false }
  }

  return <section className="preferences-section" aria-labelledby="conversation-data-title">
    <div className="preferences-heading"><h3 id="conversation-data-title">Conversation data</h3></div>
    <div className="preferences-card preference-row">
      <span className="preference-icon" aria-hidden="true"><Trash2 size={17} /></span>
      <div className="preference-copy"><h4>Delete conversations</h4><p>Choose which saved conversations to remove.</p></div>
      <Button variant="danger" disabled={unavailable || busy} onClick={() => { setResult(''); setError(''); setModes([]); setKinds([]); setOpen(true) }}>Delete conversations</Button>
    </div>
    {unavailable && <p className="preferences-status" role="status">End the active conversation or wait for the current operation before deleting.</p>}
    {result && <p className="preferences-status" role="status">{result}</p>}
    <dialog ref={dialogRef} className="delete-conversations-dialog" aria-labelledby="delete-conversations-title" aria-describedby="delete-conversations-description" onClose={() => setOpen(false)} onCancel={(event) => { if (busy) event.preventDefault() }}>
      <div className="delete-conversations-header"><h2 id="delete-conversations-title">Delete conversations</h2><Button variant="ghost" size="icon" aria-label="Close" disabled={busy} onClick={() => setOpen(false)}><X size={18} aria-hidden="true" /></Button></div>
      <p id="delete-conversations-description">Choose at least one mode and one conversation type. All matching saved conversations and their attachments will be permanently removed.</p>
      <fieldset className="deletion-options"><legend>Mode</legend><div>
        {(['work', 'personal'] as const).map((value) => <Checkbox key={value} isDisabled={busy} isSelected={modes.includes(value)} onChange={(selected) => setModes((current) => selected ? [...current, value] : current.filter((item) => item !== value))}>{value === 'work' ? 'Work' : 'Personal'}</Checkbox>)}
      </div></fieldset>
      <fieldset className="deletion-options"><legend>Conversation type</legend><div>
        {(['text', 'voice'] as const).map((value) => <Checkbox key={value} isDisabled={busy} isSelected={kinds.includes(value)} onChange={(selected) => setKinds((current) => selected ? [...current, value] : current.filter((item) => item !== value))}>{value === 'text' ? 'Text' : 'Voice'}</Checkbox>)}
      </div></fieldset>
      <p>Delete all removes both types in both modes. If an open conversation is removed, its unsaved voice transcript or draft attachments will also be discarded. Conversations without an identifiable owner are not included.</p>
      {busy && <LoadingState label={progress || 'Deleting conversations…'} />}
      {error && <p className="delete-conversations-error" role="alert">{error}</p>}
      <div className="delete-conversations-actions"><Button variant="danger" disabled={busy || unavailable} onClick={() => void confirmDeletion({ modes: ['work', 'personal'], kinds: ['text', 'voice'] })}>Delete all</Button><Button variant="danger" disabled={busy || unavailable || modes.length === 0 || kinds.length === 0} onClick={() => void confirmDeletion({ modes, kinds })}>Delete selected</Button></div>
    </dialog>
  </section>
}
