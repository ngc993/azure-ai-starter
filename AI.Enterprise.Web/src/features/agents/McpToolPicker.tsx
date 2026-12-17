import { Checkbox } from '@adobe/react-spectrum'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'

export type McpToolOption = { name: string; description: string; modes: ('work' | 'personal')[] }

type Props = {
  mode: 'work' | 'personal' | 'both'
  value: string[] | null
  tools: McpToolOption[]
  loading: boolean
  error: boolean
  disabled: boolean
  onChange: (names: string[]) => void
  onRetry: () => void
}

export function McpToolPicker({ mode, value, tools, loading, error, disabled, onChange, onRetry }: Props) {
  const available = tools.filter((tool) => mode !== 'both' && tool.modes.includes(mode))
  const names = available.map((tool) => tool.name)
  const selected = value ?? names
  const unavailable = selected.filter((name) => !names.includes(name))
  const selectedCount = names.filter((name) => selected.includes(name)).length

  return (
    <fieldset className="mcp-tool-picker" aria-busy={loading}>
      <legend>Available MCP functionalities</legend>
      <p>Choose which {mode === 'work' ? 'Work' : 'Personal'} functionalities this agent may use.</p>
      {loading ? <LoadingState label="Loading MCP functionalities…" /> : error ? <div className="mcp-tool-feedback" role="alert">
        <p>Unable to load MCP functionalities. Retry before saving an agent with MCP enabled.</p>
        <Button variant="secondary" disabled={disabled} onClick={onRetry}>Retry functionalities</Button>
      </div> : <>
        {available.length === 0 ? <p>No MCP functionalities are available in this mode.</p> : <>
          <div className="mcp-tool-selection-actions">
            <span>{selectedCount} of {available.length} selected</span>
            <Button variant="ghost" disabled={disabled || selectedCount === names.length && unavailable.length === 0} onClick={() => onChange(names)}>Select all</Button>
            <Button variant="ghost" disabled={disabled || selected.length === 0} onClick={() => onChange([])}>Clear selection</Button>
          </div>
          <div className="mcp-tool-options">{available.map((tool) => <div className="mcp-tool-option" key={tool.name}>
            <Checkbox isDisabled={disabled} isSelected={selected.includes(tool.name)} onChange={(checked) => onChange(
              checked ? [...selected.filter((name) => name !== tool.name), tool.name].sort() : selected.filter((name) => name !== tool.name)
            )}>{tool.description}</Checkbox>
          </div>)}</div>
        </>}
        {unavailable.length > 0 && <div className="mcp-tool-feedback" role="alert">
          <p>Some saved functionalities are no longer available in this mode. Remove them before saving.</p>
          <Button variant="secondary" disabled={disabled} onClick={() => onChange(selected.filter((name) => names.includes(name)))}>Remove unavailable selections</Button>
        </div>}
        {selected.length === 0 && <p className="mcp-tool-empty" role="status">No MCP functionalities selected. This agent will not be able to invoke MCP tools.</p>}
      </>}
    </fieldset>
  )
}
