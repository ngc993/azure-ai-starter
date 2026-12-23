import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { workspacePaths } from '../../routing/paths'
import type { AccountInfo } from '@azure/msal-browser'
import { Settings, UserRound } from 'lucide-react'
import { identityConfigured, initializeIdentity } from './identity'
import { useGraphProfile } from './GraphProfile'
import { LoadingState } from '../../shared/ui/LoadingState'
import './profile.css'

export function UserProfile({ settingsActive, navigationDisabled = false }: { settingsActive: boolean; navigationDisabled?: boolean }) {
  const [account, setAccount] = useState<AccountInfo | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const profile = useGraphProfile()

  useEffect(() => {
    let mounted = true
    initializeIdentity().then((current) => {
      if (mounted) setAccount(current)
    }).catch(() => {
      if (mounted) setError('Unable to load your Microsoft account.')
    }).finally(() => {
      if (mounted) setLoading(false)
    })
    return () => { mounted = false }
  }, [])

  const name = profile.user?.displayName || account?.name || account?.username
  const subtitle = profile.user?.jobTitle || profile.user?.mail || account?.username
  const initials = name?.trim().split(/\s+/).slice(0, 2).map((part) => part[0]).join('').toLocaleUpperCase()

  return (
    <div className="sidebar-footer user-profile" aria-label="Current user">
      <div className="profile-row">
        <span className="profile-avatar" aria-hidden="true">{profile.photoUrl ? <img src={profile.photoUrl} alt="" /> : initials || <UserRound size={17} />}</span>
        <div className="profile-details">
          {loading ? <LoadingState label="Loading profile…" /> : <strong title={name || undefined}>{name || (identityConfigured ? 'Not signed in' : 'Profile unavailable')}</strong>}
          <small title={subtitle || undefined}>{subtitle || (identityConfigured ? 'Microsoft account' : 'Microsoft identity not configured')}</small>
        </div>
        <Link to={workspacePaths.settings} className="profile-settings" aria-label="Settings" title="Settings" aria-current={settingsActive ? 'page' : undefined} aria-disabled={navigationDisabled || undefined} tabIndex={navigationDisabled ? -1 : undefined} onClick={(event) => { if (navigationDisabled) event.preventDefault() }}><Settings size={17} aria-hidden="true" /></Link>
      </div>
      {error && <p className="profile-error" role="status">{error}</p>}
    </div>
  )
}
