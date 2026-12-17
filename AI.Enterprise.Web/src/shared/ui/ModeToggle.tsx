import * as ToggleGroup from '@radix-ui/react-toggle-group'
import { BriefcaseBusiness, House } from 'lucide-react'
import type { Mode } from '../types'

type ModeToggleProps = {
  value: Mode
  disabled: boolean
  onChange: (value: Mode) => void
}

// Radix supplies the keyboard and selection behavior for this shadcn-style control.
export function ModeToggle({ value, disabled, onChange }: ModeToggleProps) {
  return (
    <ToggleGroup.Root className="mode-selector" data-active={value} type="single" value={value} disabled={disabled}
      aria-label="Conversation mode" onValueChange={(next) => {
        if (next === 'work' || next === 'personal') onChange(next)
      }}>
      <span className="mode-selector-indicator" aria-hidden="true" />
      <ToggleGroup.Item value="work"><BriefcaseBusiness size={21} aria-hidden="true" />Work</ToggleGroup.Item>
      <ToggleGroup.Item value="personal"><House size={21} aria-hidden="true" />Personal</ToggleGroup.Item>
    </ToggleGroup.Root>
  )
}
