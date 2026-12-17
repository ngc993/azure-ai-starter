import { Cpu, ShieldCheck, UserRound, Wrench } from 'lucide-react'

const tabs = [
  { id: 'general', label: 'General', icon: UserRound },
  { id: 'behavior', label: 'Instructions & model', icon: Cpu },
  { id: 'tools', label: 'Tools', icon: Wrench },
  { id: 'access', label: 'Access', icon: ShieldCheck },
] as const

export type AgentConfigurationTab = typeof tabs[number]['id']

type Props = {
  id: string
  value: AgentConfigurationTab
  changedTabs: ReadonlySet<AgentConfigurationTab>
  disabled: boolean
  onChange: (tab: AgentConfigurationTab) => void
}

export function AgentConfigurationTabs({ id, value, changedTabs, disabled, onChange }: Props) {
  return (
    <div className="agent-editor-tabs" role="tablist" aria-label="Agent configuration">
      {tabs.map((tab, index) => <button key={tab.id} id={`${id}-tab-${tab.id}`} type="button" role="tab"
        aria-selected={value === tab.id} aria-controls={`${id}-panel-${tab.id}`}
        aria-label={`${tab.label}${changedTabs.has(tab.id) ? ', unsaved changes' : ''}`}
        tabIndex={value === tab.id ? 0 : -1} disabled={disabled} onClick={() => onChange(tab.id)}
        onKeyDown={(event) => {
          if (event.altKey || event.ctrlKey || event.metaKey) return
          let next: number
          switch (event.key) {
            case 'ArrowRight': next = (index + 1) % tabs.length; break
            case 'ArrowLeft': next = (index + tabs.length - 1) % tabs.length; break
            case 'Home': next = 0; break
            case 'End': next = tabs.length - 1; break
            default: return
          }
          event.preventDefault()
          onChange(tabs[next].id)
          document.getElementById(`${id}-tab-${tabs[next].id}`)?.focus()
        }}>
        <tab.icon size={16} aria-hidden="true" />
        <span>{tab.label}</span>
        {changedTabs.has(tab.id) && <span className="agent-tab-dirty" aria-hidden="true" />}
      </button>)}
    </div>
  )
}
