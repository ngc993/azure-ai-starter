import { Settings2, ShieldCheck } from 'lucide-react'
import { Link } from 'react-router'
import { workspacePaths } from '../../routing/paths'
import './settings-tabs.css'

type SettingsTab = 'settings' | 'admin'

export function SettingsNavigation({ value, showAdmin, disabled = false }: { value: SettingsTab; showAdmin: boolean; disabled?: boolean }) {
  return (
    <nav className="settings-navigation" aria-label="Settings sections">
      <p className="settings-navigation-label">Settings</p>
      <Link to={workspacePaths.settings} aria-disabled={disabled || undefined} tabIndex={disabled ? -1 : undefined} aria-current={value === 'settings' ? 'page' : undefined} onClick={(event) => { if (disabled) event.preventDefault() }}><Settings2 size={16} aria-hidden="true" /> Preferences</Link>
      {showAdmin && <Link to={workspacePaths.admin} aria-disabled={disabled || undefined} tabIndex={disabled ? -1 : undefined} aria-current={value === 'admin' ? 'page' : undefined} onClick={(event) => { if (disabled) event.preventDefault() }}><ShieldCheck size={16} aria-hidden="true" /> Admin</Link>}
    </nav>
  )
}
