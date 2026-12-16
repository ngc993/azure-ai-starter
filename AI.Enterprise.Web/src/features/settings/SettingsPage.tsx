import { UserPreferences } from './UserPreferences'
import { useState } from 'react'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { BriefcaseBusiness, Building2, LogOut, Mail, MapPin, ShieldCheck } from 'lucide-react'

import { useGraphProfile } from '../profile/GraphProfile'
import { initializeIdentity, signOut } from '../profile/identity'
import { ProfilePhotoEditor } from '../profile/ProfilePhotoEditor'
import { DeleteConversations } from './DeleteConversations'
import type { ConversationDeletionSelection } from './conversationDeletion'

export function SettingsPage({ accessState, onAuthorize, onRetry, deletingConversations, deletionProgress, deletionUnavailable, onDeleteConversations }: { accessState: string; onAuthorize: () => void; onRetry: () => void; deletingConversations: boolean; deletionProgress: string; deletionUnavailable: boolean; onDeleteConversations: (selection: ConversationDeletionSelection) => Promise<{ deleted: number; failed: number }> }) {
  const profile = useGraphProfile()
  const name = profile.user?.displayName || 'Microsoft account'
  const [signingOut, setSigningOut] = useState(false)
  const [signOutError, setSignOutError] = useState('')
  async function handleSignOut() {
    setSignOutError('')
    setSigningOut(true)
    try {
      const account = await initializeIdentity()
      if (!account) throw new Error('No signed-in account')
      await signOut(account)
    } catch {
      setSignOutError('Unable to sign out. Please try again.')
      setSigningOut(false)
    }
  }
  return (
    <section className="settings-view" aria-label="User preferences">
      <section className="preferences-section" aria-labelledby="profile-settings-title">
        <div className="preferences-heading"><h3 id="profile-settings-title">Your profile</h3><p>Your Microsoft account information.</p></div>
        <div className="preferences-card profile-summary">
          <div className="profile-summary-main">
            <ProfilePhotoEditor />
            <div className="profile-summary-details"><h4>{name}</h4><p>{profile.user?.jobTitle || 'Microsoft account'}</p></div>
          </div>
          {profile.state === 'loading' && <LoadingState label="Loading profile…" />}
          {profile.state === 'consent' && <Button onClick={() => void profile.authorize()}>Connect profile</Button>}
          {profile.state === 'error' && <Button onClick={profile.retry}>Retry</Button>}
          <div className="profile-summary-meta">
            {(profile.user?.mail || profile.user?.userPrincipalName) && <span><Mail size={14} aria-hidden="true" />{profile.user.mail || profile.user.userPrincipalName}</span>}
            {profile.user?.department && <span><Building2 size={14} aria-hidden="true" />{profile.user.department}</span>}
            {profile.user?.officeLocation && <span><BriefcaseBusiness size={14} aria-hidden="true" />{profile.user.officeLocation}</span>}
            {(profile.user?.city || profile.user?.country) && <span><MapPin size={14} aria-hidden="true" />{[profile.user.city, profile.user.country].filter(Boolean).join(', ')}</span>}
          </div>
        </div>
        {profile.state === 'consent' && <p className="preferences-status" role="status">Allow Microsoft Graph access to personalize your workspace.</p>}
        {profile.state === 'error' && <p className="preferences-status" role="status">Microsoft profile information is unavailable.</p>}
      </section>
      <UserPreferences />
      <DeleteConversations busy={deletingConversations} progress={deletionProgress} unavailable={deletionUnavailable} onDelete={onDeleteConversations} />
      {(accessState === 'consent' || accessState === 'error') && <section className="preferences-section" aria-labelledby="access-settings-title">
        <div className="preferences-heading"><h3 id="access-settings-title">Administrator access</h3></div>
        <div className="preferences-card preference-row"><span className="preference-icon" aria-hidden="true"><ShieldCheck size={17} /></span><div className="preference-copy"><h4>{accessState === 'consent' ? 'Check your access' : 'Access unavailable'}</h4><p>{accessState === 'consent' ? 'Authorize access to check your administrator group membership.' : 'Unable to check administrator access.'}</p></div><Button onClick={accessState === 'consent' ? onAuthorize : onRetry}>{accessState === 'consent' ? 'Authorize' : 'Retry'}</Button></div>
      </section>}
      <section className="preferences-section" aria-labelledby="account-settings-title">
        <div className="preferences-heading"><h3 id="account-settings-title">Account</h3></div>
        <div className="preferences-card preference-row"><span className="preference-icon" aria-hidden="true"><LogOut size={17} /></span><div className="preference-copy"><h4>Sign out</h4><p>End your session on this browser.</p></div><Button onClick={() => void handleSignOut()} disabled={signingOut}>{signingOut ? 'Signing out…' : 'Sign out'}</Button></div>
        {signOutError && <p className="preferences-status" role="alert">{signOutError}</p>}
      </section>
    </section>
  )
}
