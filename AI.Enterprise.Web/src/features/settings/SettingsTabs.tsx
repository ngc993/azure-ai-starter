import { Settings2, ShieldCheck } from 'lucide-react'
import './settings-tabs.css'

type SettingsTab = 'settings' | 'admin'

export function SettingsNavigation({ value, showAdmin, disabled = false, onChange }: { value: SettingsTab; showAdmin: boolean; disabled?: boolean; onChange: (value: SettingsTab) => boolean }) {
  return (
    <nav className="settings-navigation" aria-label="Settings sections">
      <p className="settings-navigation-label">Settings</p>
      <button type="button" disabled={disabled} aria-current={value === 'settings' ? 'page' : undefined} onClick={() => onChange('settings')}><Settings2 size={16} aria-hidden="true" /> Preferences</button>
      {showAdmin && <button type="button" disabled={disabled} aria-current={value === 'admin' ? 'page' : undefined} onClick={() => onChange('admin')}><ShieldCheck size={16} aria-hidden="true" /> Admin</button>}
    </nav>
  )
}
