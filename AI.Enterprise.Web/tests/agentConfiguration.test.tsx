// @vitest-environment jsdom
import { act, Children, isValidElement, useState, type ReactNode } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AgentSettings } from '../src/features/agents/AgentSettings'

// Keep form state and navigation real while isolating Spectrum rendering and Graph authentication.
vi.mock('@adobe/react-spectrum', () => {
  type TextProps = { label: string; value: string; isDisabled?: boolean; isRequired?: boolean; onChange: (value: string) => void }
  type ToggleProps = { children?: ReactNode; isSelected: boolean; isDisabled?: boolean; onChange: (value: boolean) => void; 'aria-label'?: string }
  const toggle = (props: ToggleProps, role?: 'switch') => <label>
    <input type="checkbox" role={role} aria-label={props['aria-label'] ?? (typeof props.children === 'string' ? props.children : undefined)}
      checked={props.isSelected} disabled={props.isDisabled} onChange={(event) => props.onChange(event.target.checked)} />
    {props.children}
  </label>
  return {
    TextField: (props: TextProps) => <label>{props.label}<input aria-label={props.label} required={props.isRequired}
      disabled={props.isDisabled} value={props.value} onChange={(event) => props.onChange(event.target.value)} /></label>,
    TextArea: (props: TextProps) => <label>{props.label}<textarea aria-label={props.label} required={props.isRequired}
      disabled={props.isDisabled} value={props.value} onChange={(event) => props.onChange(event.target.value)} /></label>,
    Checkbox: (props: ToggleProps) => toggle(props),
    Switch: (props: ToggleProps) => toggle(props, 'switch'),
    Item: () => null,
    Picker: (props: { label: string; selectedKey: string | null; isDisabled?: boolean; children: ReactNode; onSelectionChange: (key: string) => void }) =>
      <label>{props.label}<select aria-label={props.label} value={props.selectedKey ?? ''} disabled={props.isDisabled}
        onChange={(event) => props.onSelectionChange(event.target.value)}>
        {Children.map(props.children, (child) => isValidElement<{ children: ReactNode }>(child)
          ? <option value={String(child.key).replace(/^\.\$/, '')}>{child.props.children}</option> : null)}
      </select></label>,
  }
})
vi.mock('../src/features/agents/AdminChatSettings', () => ({ AdminChatSettings: () => null }))
vi.mock('../src/features/agents/GroupPicker', () => ({
  GroupPicker: function GroupPicker({ onChange }: { onChange: (ids: string[]) => void }) {
    const [query, setQuery] = useState('')
    return <div><input aria-label="Group search" value={query} onChange={(event) => setQuery(event.target.value)} />
      <button type="button" onClick={() => onChange([])}>Clear groups</button></div>
  },
}))

type Agent = {
  id: string; name: string; description: string; systemPrompt: string; deploymentName: string; kind: string
  enabled: boolean; useGreetingMiddleware: boolean; useMcpTools: boolean; icon: string
  mode: string; access: string; allowedGroupIds: string[]; allowedMcpTools: string[] | null
}
const makeAgent = (): Agent => ({
  id: 'example', name: 'Example agent', description: 'Help the user.', systemPrompt: 'Use reliable sources.',
  deploymentName: 'fixture-model', kind: 'specialist', enabled: true, useGreetingMiddleware: false,
  useMcpTools: true, icon: 'bot', mode: 'work', access: 'groups',
  allowedGroupIds: ['11111111-1111-4111-8111-111111111111'], allowedMcpTools: ['get_utc_time'],
})
const catalog = [
  { name: 'get_utc_time', description: 'Get the current date and time in UTC.', modes: ['work'] },
  { name: 'get_daily_wellbeing_tip', description: 'Get a general daily wellbeing tip.', modes: ['personal'] },
]
let root: Root
let sourceAgent: Agent
let writes: Agent[]
let catalogFails: boolean
const adminFetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>()
const dirty = vi.fn()
const busy = vi.fn()
const json = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })

beforeEach(() => {
  vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true)
  vi.stubGlobal('requestAnimationFrame', (callback: FrameRequestCallback) => setTimeout(() => callback(Date.now()), 0))
  sourceAgent = makeAgent()
  writes = []
  catalogFails = false
  vi.clearAllMocks()
  adminFetch.mockImplementation(async (url, init) => {
    if (init?.method === 'PUT') {
      writes.push(JSON.parse(String(init.body)) as Agent)
      return new Response(null, { status: 204 })
    }
    if (url === '/api/agents') return json([sourceAgent])
    if (url === '/api/agents/deployments') return json(['fixture-model'])
    if (url === '/api/agents/mcp-tools') return catalogFails ? new Response(null, { status: 503 }) : json(catalog)
    throw new Error(`Unexpected fixture endpoint: ${url}`)
  })
  const container = document.createElement('div')
  const header = document.createElement('div')
  header.id = 'fixture-header'
  document.body.append(header, container)
  root = createRoot(container)
})

afterEach(async () => {
  await act(async () => root.unmount())
  document.body.replaceChildren()
  vi.unstubAllGlobals()
})

async function openAgent() {
  await act(async () => {
    root.render(<AgentSettings headerSlot={document.getElementById('fixture-header')} adminFetch={adminFetch}
      onDirtyChange={dirty} onSavingChange={busy} />)
  })
  await click(document.querySelector<HTMLButtonElement>('.agent-card')!)
}
async function click(element: HTMLElement) { await act(async () => element.click()) }
function button(text: string) {
  const found = [...document.querySelectorAll<HTMLButtonElement>('button')].find((item) => item.textContent?.trim() === text)
  expect(found, `button: ${text}`).toBeDefined()
  return found!
}
function field<T extends HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>(label: string): T {
  const found = [...document.querySelectorAll('input, textarea, select')].find((item) => item.getAttribute('aria-label') === label)
  expect(found, `field: ${label}`).toBeDefined()
  return found as T
}
async function text(label: string, value: string) {
  const control = field<HTMLInputElement | HTMLTextAreaElement>(label)
  const prototype = control.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype
  await act(async () => {
    Object.getOwnPropertyDescriptor(prototype, 'value')!.set!.call(control, value)
    control.dispatchEvent(new Event('input', { bubbles: true }))
  })
}
async function select(label: string, value: string) {
  const control = field<HTMLSelectElement>(label)
  await act(async () => {
    control.value = value
    control.dispatchEvent(new Event('change', { bubbles: true }))
  })
}
function panel(section: string) { return document.querySelector<HTMLElement>(`[role="tabpanel"][data-section="${section}"]`)! }

describe('agent configuration navigation and drafts', () => {
  it('connects each tab to its persistent panel and provides roving keyboard focus', async () => {
    await openAgent()
    const general = button('General')
    expect(general.getAttribute('aria-selected')).toBe('true')
    general.focus()
    for (const [key, expected] of [['ArrowLeft', 'Access'], ['Home', 'General'], ['ArrowRight', 'Instructions & model'], ['End', 'Access']]) {
      await act(async () => document.activeElement?.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true })))
      const active = button(expected)
      expect(document.activeElement).toBe(active)
      expect(active.getAttribute('aria-selected')).toBe('true')
      expect(active.tabIndex).toBe(0)
      const target = document.getElementById(active.getAttribute('aria-controls')!)!
      expect(target.hidden).toBe(false)
      expect(target.getAttribute('aria-labelledby')).toBe(active.id)
    }
    expect(document.querySelectorAll('[role="tabpanel"]')).toHaveLength(4)
    expect(document.querySelectorAll('[role="tab"][tabindex="0"]')).toHaveLength(1)
    await act(async () => button('Access').dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', ctrlKey: true, bubbles: true })))
    expect(button('Access').getAttribute('aria-selected')).toBe('true')
  })

  it('keeps form and group-search state when moving between tabs', async () => {
    await openAgent()
    await text('Name', 'My draft')
    await click(button('Access'))
    await text('Group search', 'Engineering')
    await click(button('General'))
    expect(field<HTMLInputElement>('Name').value).toBe('My draft')
    await click(button('Access'))
    expect(field<HTMLInputElement>('Group search').value).toBe('Engineering')
    expect(panel('general').hidden).toBe(true)
    expect(dirty).toHaveBeenLastCalledWith(true)
  })

  it('saves edits from every tab in one request and clears dirty markers', async () => {
    await openAgent()
    await text('Name', 'Updated agent')
    await click(button('Instructions & model'))
    await text('System prompt', 'Use tools carefully.')
    await click(button('Tools'))
    await click(field<HTMLInputElement>(catalog[0].description))
    await click(button('Access'))
    await select('Agent access', 'all')
    expect(document.querySelectorAll('.agent-tab-dirty')).toHaveLength(4)
    await click(button('Save all changes'))
    expect(writes).toHaveLength(1)
    expect(writes[0]).toMatchObject({
      name: 'Updated agent', systemPrompt: 'Use tools carefully.', useMcpTools: true,
      allowedMcpTools: [], access: 'all', allowedGroupIds: [],
    })
    expect(document.querySelectorAll('.agent-tab-dirty')).toHaveLength(0)
    expect(button('Save all changes').disabled).toBe(true)
    expect(dirty).toHaveBeenLastCalledWith(false)
  })

  it('discards the entire draft including hidden-panel edits', async () => {
    await openAgent()
    await text('Name', 'Temporary name')
    await click(button('Tools'))
    await click(button('Clear selection'))
    await click(button('Discard changes'))
    expect(field<HTMLInputElement>('Name').value).toBe(sourceAgent.name)
    expect(field<HTMLInputElement>(catalog[0].description).checked).toBe(true)
    expect(document.querySelectorAll('.agent-tab-dirty')).toHaveLength(0)
    expect(writes).toHaveLength(0)
  })

  it('clears functionality selection when mode changes and shows only matching functions', async () => {
    await openAgent()
    await select('Conversation mode', 'personal')
    await click(button('Tools'))
    expect(field<HTMLInputElement>(catalog[1].description).checked).toBe(false)
    expect(document.body.textContent).not.toContain(catalog[0].description)
    await click(field<HTMLInputElement>(catalog[1].description))
    await click(button('Save all changes'))
    expect(writes[0]).toMatchObject({ mode: 'personal', allowedMcpTools: ['get_daily_wellbeing_tip'] })
  })

  it('retains the selection while MCP is toggled off and back on', async () => {
    await openAgent()
    await click(button('Tools'))
    await click(field<HTMLInputElement>('Enable MCP tools'))
    expect(document.querySelector('.mcp-tool-picker')).toBeNull()
    await click(field<HTMLInputElement>('Enable MCP tools'))
    expect(field<HTMLInputElement>(catalog[0].description).checked).toBe(true)
  })
})

describe('validation across hidden panels', () => {
  it.each([
    ['Name', '', 'General', 'general'],
    ['System prompt', '   ', 'Instructions & model', 'behavior'],
  ])('reveals the tab containing invalid %s before saving', async (label, value, editTab, expectedPanel) => {
    await openAgent()
    await click(button(editTab))
    await text(label, value)
    await click(button('Access'))
    expect(document.querySelector<HTMLFormElement>('.agent-editor-form')!.noValidate).toBe(true)
    await click(button('Save all changes'))
    expect(panel(expectedPanel).hidden).toBe(false)
    expect(document.querySelector('.agent-save-feedback')!.getAttribute('role')).toBe('alert')
    expect(writes).toHaveLength(0)
  })

  it('reveals Access when a restricted agent has no security groups', async () => {
    await openAgent()
    await click(button('Access'))
    await click(button('Clear groups'))
    await click(button('General'))
    await click(button('Save all changes'))
    expect(panel('access').hidden).toBe(false)
    expect(document.querySelector('.agent-save-feedback')!.textContent).toContain('Microsoft Entra security groups')
    expect(writes).toHaveLength(0)
  })

  it('reveals Tools on catalog failure, allows retry, and keeps the selected functions', async () => {
    catalogFails = true
    await openAgent()
    await text('Name', 'Updated name')
    await click(button('Save all changes'))
    expect(panel('tools').hidden).toBe(false)
    expect(writes).toHaveLength(0)
    catalogFails = false
    await click(button('Retry functionalities'))
    expect(field<HTMLInputElement>(catalog[0].description).checked).toBe(true)
    await click(button('Save all changes'))
    expect(writes[0].allowedMcpTools).toEqual(['get_utc_time'])
  })
})
