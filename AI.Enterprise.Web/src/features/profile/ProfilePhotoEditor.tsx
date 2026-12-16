import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { ImagePlus, Pencil, RotateCcw, UserRound, X } from 'lucide-react'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { useGraphProfile } from './GraphProfile'
import './profile-photo-editor.css'

export function ProfilePhotoEditor() {
  const profile = useGraphProfile()
  const [open, setOpen] = useState(false)
  const [error, setError] = useState('')
  const dialogRef = useRef<HTMLDialogElement>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const initials = profile.user?.displayName?.trim().split(/\s+/).slice(0, 2).map((part) => part[0]).join('').toLocaleUpperCase()
  const saving = profile.photoState === 'saving'

  useEffect(() => {
    const dialog = dialogRef.current
    if (!dialog) return
    if (open && !dialog.open) dialog.showModal()
    else if (!open && dialog.open) dialog.close()
  }, [open])

  async function handlePhotoChange(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (!file) return
    setError('')
    try { await profile.uploadPhoto(file) }
    catch (failure) { setError(failure instanceof Error ? failure.message : 'Unable to save your photo. Please try again.') }
  }

  async function handlePhotoRemoval() {
    setError('')
    try { await profile.removePhoto() }
    catch (failure) { setError(failure instanceof Error ? failure.message : 'Unable to remove your photo. Please try again.') }
  }

  const avatar = <span className="profile-photo-avatar" aria-hidden="true">{profile.photoUrl ? <img src={profile.photoUrl} alt="" /> : initials || <UserRound size={22} />}</span>

  return <>
    <button className="profile-photo-trigger" type="button" aria-label="Edit profile photo" title="Edit profile photo" onClick={() => { setError(''); setOpen(true) }}>
      {avatar}<span className="profile-photo-pencil" aria-hidden="true"><Pencil size={13} /></span>
    </button>
    <dialog ref={dialogRef} className="profile-photo-dialog" aria-labelledby="photo-dialog-title" aria-describedby="photo-dialog-description" onClose={() => setOpen(false)} onCancel={(event) => { if (saving) event.preventDefault() }}>
      <div className="profile-photo-dialog-header"><h2 id="photo-dialog-title">Profile photo</h2><Button variant="ghost" size="icon" aria-label="Close" disabled={saving} onClick={() => setOpen(false)}><X size={18} aria-hidden="true" /></Button></div>
      <p id="photo-dialog-description">Choose a photo for this app. It will sync across your devices.</p>
      <div className="profile-photo-preview">{avatar}</div>
      <p className="profile-photo-help">PNG, JPEG or WebP, up to 2 MB.</p>
      <input ref={inputRef} type="file" accept="image/png,image/jpeg,image/webp" hidden onChange={(event) => void handlePhotoChange(event)} aria-label="Choose profile photo" />
      <div className="profile-photo-dialog-actions">
        {profile.photoState === 'consent' ? <Button variant="primary" onClick={() => void profile.authorizePhoto()}>Enable photo sync</Button> : profile.photoState === 'error' ? <Button onClick={profile.retryPhoto}>Retry photo sync</Button> : <>
          <Button variant="primary" disabled={profile.photoState !== 'ready'} onClick={() => inputRef.current?.click()}><ImagePlus size={16} aria-hidden="true" />{profile.hasCustomPhoto ? 'Change photo' : 'Upload photo'}</Button>
          {profile.hasCustomPhoto && <Button disabled={profile.photoState !== 'ready'} onClick={() => void handlePhotoRemoval()}><RotateCcw size={16} aria-hidden="true" />Use Microsoft photo</Button>}
        </>}
      </div>
      {profile.photoState === 'loading' && <LoadingState className="profile-photo-status" label="Loading photo…" />}
      {saving && <LoadingState className="profile-photo-status" label="Saving photo…" />}
      {profile.photoState === 'consent' && <p className="profile-photo-status" role="status">Allow access to save your photo across devices.</p>}
      {profile.photoState === 'error' && <p className="profile-photo-status" role="status">Photo sync is unavailable.</p>}
      {error && <p className="profile-photo-error" role="alert">{error}</p>}
    </dialog>
  </>
}
