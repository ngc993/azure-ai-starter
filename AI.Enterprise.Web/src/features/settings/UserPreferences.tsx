import { Item, Picker } from '@adobe/react-spectrum'
import { BriefcaseBusiness, Sparkles } from 'lucide-react'
import { useUserPreferences } from './UserPreferencesProvider'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import './preferences.css'

export function UserPreferences() {
  const { preferences, saving, error, status, save, retry } = useUserPreferences()
  return (
    <section className="preferences-section" aria-labelledby="preferences-title" aria-busy={saving}>
      <div className="preferences-heading"><h3 id="preferences-title">Workspace</h3><p>Preferences are saved to your account and available across devices.</p></div>
      <div className="preferences-card preferences-options">
        <div className="preference-row">
          <span className="preference-icon" aria-hidden="true"><BriefcaseBusiness size={17} /></span>
          <div className="preference-copy"><h4>Default conversation mode</h4><p>Choose which mode opens when you return. Your current conversation stays open.</p></div>
          <Picker aria-label="Default conversation mode" selectedKey={preferences.defaultMode} isDisabled={saving} onSelectionChange={(key) => {
            if ((key === 'work' || key === 'personal') && key !== preferences.defaultMode) void save({ defaultMode: key })
          }}>
            <Item key="work">Work</Item>
            <Item key="personal">Personal</Item>
          </Picker>
        </div>
        <div className="preference-row">
          <span className="preference-icon" aria-hidden="true"><Sparkles size={17} /></span>
          <div className="preference-copy"><h4>Animations</h4><p>Adjust motion throughout the workspace. Device setting follows each device's accessibility preference.</p></div>
          <Picker aria-label="Animations" selectedKey={preferences.motion} isDisabled={saving} onSelectionChange={(key) => {
            if ((key === 'system' || key === 'full' || key === 'reduced') && key !== preferences.motion) void save({ motion: key })
          }}>
            <Item key="system">Use device setting</Item>
            <Item key="full">On</Item>
            <Item key="reduced">Reduced</Item>
          </Picker>
        </div>
      </div>
      {saving ? <LoadingState className="preferences-status" label="Saving preferences…" /> : error ? <div className="preferences-status"><p role="alert">{error}</p><Button variant="ghost" onClick={retry}>Reload preferences</Button></div> : <p className="preferences-status" role="status">{status}</p>}
    </section>
  )
}
