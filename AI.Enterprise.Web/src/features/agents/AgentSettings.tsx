import './agents.css'
import { useEffect, useId, useState, type FormEvent } from 'react'
import { createPortal } from 'react-dom'
import { Checkbox, Item, Picker, Switch, TextArea, TextField } from '@adobe/react-spectrum'
import { ArrowLeft, ArrowUpRight, Bot, BriefcaseBusiness, Cpu, GitBranch, Layers, Save, ShieldCheck, UserRound, Wrench } from 'lucide-react'
import { Button as WorkspaceButton } from '../../shared/ui/Button'
import { AgentIcon, agentIcons } from '../../shared/ui/AgentIcon'
import { LoadingState } from '../../shared/ui/LoadingState'
import { AdminChatSettings } from './AdminChatSettings'
import { GroupPicker } from './GroupPicker'
import { McpToolPicker, type McpToolOption } from './McpToolPicker'
import { AgentConfigurationTabs, type AgentConfigurationTab } from './AgentConfigurationTabs'

type Agent = {
  id: string
  name: string
  description: string
  systemPrompt: string
  deploymentName: string
  kind: string
  enabled: boolean
  useGreetingMiddleware: boolean
  useMcpTools: boolean
  icon: string
  mode: 'work' | 'personal' | 'both'
  access: 'all' | 'groups'
  allowedGroupIds: string[] | null
  allowedMcpTools: string[] | null
}

const tabFields: Record<AgentConfigurationTab, (keyof Agent)[]> = {
  general: ['name', 'description', 'icon', 'mode', 'enabled'],
  behavior: ['systemPrompt', 'deploymentName', 'useGreetingMiddleware'],
  tools: ['useMcpTools', 'allowedMcpTools'],
  access: ['access', 'allowedGroupIds'],
}

export function AgentSettings({ headerSlot, adminFetch, onDirtyChange, onSavingChange }: { headerSlot: HTMLElement | null; adminFetch: (url: string, init?: RequestInit) => Promise<Response>; onDirtyChange: (dirty: boolean) => void; onSavingChange: (saving: boolean) => void }) {
  const editorId = useId()
  const [activeTab, setActiveTab] = useState<AgentConfigurationTab>('general')
  const [saveError, setSaveError] = useState(false)
  const [agents, setAgents] = useState<Agent[]>([])
  const [agentsLoading, setAgentsLoading] = useState(true)
  const [agentsError, setAgentsError] = useState(false)
  const [agent, setAgent] = useState<Agent | null>(null)
  const [status, setStatus] = useState('')
  const [saving, setSaving] = useState(false)
  const [chatDirty, setChatDirty] = useState(false)
  const [chatSaving, setChatSaving] = useState(false)
  const [deployments, setDeployments] = useState<string[]>([])
  const [deploymentsLoading, setDeploymentsLoading] = useState(true)
  const [deploymentsError, setDeploymentsError] = useState(false)
  const [deploymentsAttempt, setDeploymentsAttempt] = useState(0)
  const [mcpTools, setMcpTools] = useState<McpToolOption[]>([])
  const [mcpToolsLoading, setMcpToolsLoading] = useState(true)
  const [mcpToolsError, setMcpToolsError] = useState(false)
  const [mcpToolsAttempt, setMcpToolsAttempt] = useState(0)

  async function openAgents() {
    setAgentsLoading(true)
    setAgentsError(false)
    setStatus('')
    try {
      const response = await adminFetch('/api/agents')
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: Agent[] = await response.json()
      setAgents(data.map((item) => ({ ...item, allowedMcpTools: item.allowedMcpTools ?? null })))
      setStatus(data.length ? '' : 'No agents found.')
    } catch (error) {
      setAgentsError(true)
      setAgent(null)
      setStatus(`Error: ${String(error)}`)
    } finally { setAgentsLoading(false) }
  }

  function showValidationError(tab: AgentConfigurationTab, message: string) {
    setActiveTab(tab)
    setStatus(message)
    setSaveError(true)
    requestAnimationFrame(() => document.getElementById(`${editorId}-panel-${tab}`)?.focus())
  }

  async function saveAgent(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!agent) return
    if (!agent.name.trim() || !agent.description.trim()) {
      showValidationError('general', 'Enter a name and description before saving.')
      return
    }
    if (!agent.systemPrompt.trim()) {
      showValidationError('behavior', 'Enter instructions for this agent before saving.')
      return
    }
    if (agent.kind !== 'router' && agent.useMcpTools && (mcpToolsLoading || mcpToolsError)) {
      showValidationError('tools', 'Load MCP functionalities before saving an agent with MCP enabled.')
      return
    }
    if (deploymentsLoading || deploymentsError || !deployments.includes(agent.deploymentName)) {
      showValidationError('behavior', deploymentsLoading ? 'Wait for model deployments to load before saving.'
        : deploymentsError ? 'Retry loading model deployments before saving.' : 'Choose a model deployment available for agents.')
      return
    }
    const groupIds = (agent.allowedGroupIds ?? []).map((id) => id.trim()).filter(Boolean)
    const groupIdPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
    if ((agent.access === 'groups' && !groupIds.length) || groupIds.length > 100 || groupIds.some((id) => !groupIdPattern.test(id))) {
      showValidationError('access', 'Select between 1 and 100 Microsoft Entra security groups before saving.')
      return
    }
    const savedAgent = {
      ...agent,
      allowedGroupIds: [...new Set(groupIds.map((id) => id.toLowerCase()))],
      allowedMcpTools: agent.kind === 'router' ? [] : agent.useMcpTools
        ? agent.allowedMcpTools ?? mcpTools.filter((tool) => agent.mode !== 'both' && tool.modes.includes(agent.mode)).map((tool) => tool.name)
        : agent.allowedMcpTools,
    }
    setSaving(true)
    setSaveError(false)
    setStatus('Saving...')
    try {
      const response = await adminFetch(`/api/agents/${encodeURIComponent(agent.id)}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(savedAgent),
      })
      if (response.status === 409) throw new Error('The agent was changed by another administrator. Reload and try again.')
      if (!response.ok) {
        const detail: unknown = await response.json().catch(() => null)
        throw new Error(typeof detail === 'string' ? detail : `Unable to save agent settings (HTTP ${response.status}).`)
      }
      setAgent(savedAgent)
      setAgents((current) => current.map((item) => item.id === agent.id ? savedAgent : item))
      setStatus('Agent settings saved.')
    } catch (error) {
      setSaveError(true)
      setStatus(`Error: ${String(error)}`)
    } finally {
      setSaving(false)
    }
  }


  useEffect(() => { void openAgents() }, [])
  useEffect(() => {
    const controller = new AbortController()
    setDeploymentsLoading(true)
    setDeploymentsError(false)
    adminFetch('/api/agents/deployments', { signal: controller.signal }).then(async (response) => {
      if (!response.ok) throw new Error('Unable to load model deployments')
      const items = await response.json() as string[]
      if (!controller.signal.aborted) { setDeployments(items); setDeploymentsLoading(false) }
    }).catch(() => {
      if (!controller.signal.aborted) { setDeployments([]); setDeploymentsError(true); setDeploymentsLoading(false) }
    })
    return () => controller.abort()
  }, [deploymentsAttempt, adminFetch])

  useEffect(() => {
    const controller = new AbortController()
    adminFetch('/api/agents/mcp-tools', { signal: controller.signal }).then(async (response) => {
      if (!response.ok) throw new Error('Unable to load MCP functionalities')
      const items = await response.json() as McpToolOption[]
      if (!controller.signal.aborted) { setMcpTools(items); setMcpToolsError(false); setMcpToolsLoading(false) }
    }).catch(() => {
      if (!controller.signal.aborted) { setMcpTools([]); setMcpToolsError(true); setMcpToolsLoading(false) }
    })
    return () => controller.abort()
  }, [mcpToolsAttempt, adminFetch])

  const originalAgent = agent ? agents.find((item) => item.id === agent.id) : undefined
  const hasChanges = !!agent && !!originalAgent && JSON.stringify(originalAgent) !== JSON.stringify(agent)
  const changedTabs = new Set((Object.keys(tabFields) as AgentConfigurationTab[]).filter((tab) =>
    agent && originalAgent && tabFields[tab].some((field) => JSON.stringify(agent[field]) !== JSON.stringify(originalAgent[field]))))
  const selectedMcpCount = agent?.allowedMcpTools?.length ??
    mcpTools.filter((tool) => agent && agent.mode !== 'both' && tool.modes.includes(agent.mode)).length
  const mcpSummary = !agent || agent.kind === 'router' ? 'Not available' : !agent.useMcpTools ? 'Disabled'
    : agent.allowedMcpTools === null && mcpToolsLoading ? 'Loading…'
    : agent.allowedMcpTools === null && mcpToolsError ? 'Unavailable' : `${selectedMcpCount} selected`
  const groupCount = agent?.allowedGroupIds?.length ?? 0
  const accessSummary = agent?.access === 'groups' ? `${groupCount} security ${groupCount === 1 ? 'group' : 'groups'}` : 'All users'

  useEffect(() => { onDirtyChange(hasChanges || chatDirty) }, [hasChanges, chatDirty, onDirtyChange])
  useEffect(() => { onSavingChange(saving || chatSaving) }, [saving, chatSaving, onSavingChange])

  const groups = [
    { id: 'work', title: 'Work', description: 'Specialists for company tasks and information.', icon: BriefcaseBusiness, items: agents.filter((item) => item.mode === 'work') },
    { id: 'personal', title: 'Personal', description: 'Specialists for everyday questions and planning.', icon: UserRound, items: agents.filter((item) => item.mode === 'personal') },
    { id: 'shared', title: 'Shared routing', description: 'Routing agents shared by Work and Personal.', icon: GitBranch, items: agents.filter((item) => item.mode === 'both') },
  ]

  function updateAgent(next: Agent) {
    setAgent(next)
    setStatus('')
    setSaveError(false)
  }

  return (
    <section className="agents-section" data-agent-mode={agent?.mode} aria-labelledby="agents-title">
      {agent ? (
        <>
          {headerSlot && createPortal(
            <WorkspaceButton variant="ghost" size="icon" aria-label="Back to all agents" title="Back to all agents" disabled={saving} onClick={() => {
              if (hasChanges && !window.confirm('Discard unsaved changes?')) return
              const previousId = agent.id
              setAgent(null)
              setStatus('')
              setSaveError(false)
              requestAnimationFrame(() => document.getElementById(`${editorId}-agent-${previousId}`)?.focus())
            }}><ArrowLeft size={16} aria-hidden="true" /></WorkspaceButton>, headerSlot)}
          <div className="agent-detail-heading">
            <span className="agent-icon"><AgentIcon name={agent.icon} /></span>
            <div><p className="agent-detail-label">{agent.kind === 'router' ? 'ROUTING AGENT' : 'SPECIALIST AGENT'}</p><h3 id="agents-title">{agent.name.trim() || 'Unnamed agent'}</h3><p>Configure identity, behavior, tools, and access.</p><span className="agent-card-mode agent-detail-mode">{agent.mode === 'both' ? <GitBranch size={13} aria-hidden="true" /> : agent.mode === 'work' ? <BriefcaseBusiness size={13} aria-hidden="true" /> : <UserRound size={13} aria-hidden="true" />}{agent.mode === 'both' ? 'Work & Personal' : agent.mode === 'work' ? 'Work' : 'Personal'}</span></div>
            <Switch isDisabled={saving} isSelected={agent.enabled} onChange={(enabled) => updateAgent({ ...agent, enabled })}>Enabled</Switch>
          </div>
          <dl className="agent-configuration-summary" aria-label="Current agent configuration">
            <div><dt>Model</dt><dd title={agent.deploymentName || undefined}>{agent.deploymentName || 'Not selected'}</dd></div>
            <div><dt>MCP functionalities</dt><dd>{mcpSummary}</dd></div>
            <div><dt>Access</dt><dd>{accessSummary}</dd></div>
          </dl>
          <form className="agent-editor-form" noValidate onSubmit={saveAgent}>
            <AgentConfigurationTabs id={editorId} value={activeTab} changedTabs={changedTabs} disabled={saving} onChange={setActiveTab} />
            <section className="agent-editor-panel" data-section="general" id={`${editorId}-panel-general`} role="tabpanel"
              aria-labelledby={`${editorId}-tab-general`} hidden={activeTab !== 'general'} tabIndex={0}>
              <div className="settings-section">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><UserRound size={17} /></span><div><h3>Agent identity</h3><p>Choose how this agent appears and where it is available.</p></div></div>
                <div className="settings-fields">
                  <TextField label="Name" isRequired isDisabled={saving} value={agent.name} onChange={(name) => updateAgent({ ...agent, name })} width="100%" />
                  <div className="agent-kind"><span>Type</span><strong>{agent.kind === 'router' ? <GitBranch size={15} aria-hidden="true" /> : <Bot size={15} aria-hidden="true" />}{agent.kind}</strong></div>
                  {agent.kind === 'router' ? <div className="agent-mode-note settings-field-wide"><GitBranch size={15} aria-hidden="true" /> This router is shared by Work and Personal.</div> : <div className="settings-field-wide"><Picker label="Conversation mode" description="This specialist is available only in the selected mode. Changing mode clears its MCP functionality selection." isRequired isDisabled={saving} selectedKey={agent.mode} onSelectionChange={(key) => { if ((key === 'work' || key === 'personal') && key !== agent.mode) updateAgent({ ...agent, mode: key, allowedMcpTools: [] }) }}><Item key="work">Work</Item><Item key="personal">Personal</Item></Picker></div>}
                  <div className="settings-field-wide"><TextArea label="Description" isRequired isDisabled={saving} value={agent.description} onChange={(description) => updateAgent({ ...agent, description })} width="100%" /></div>
                  <fieldset className="agent-icon-picker settings-field-wide" disabled={saving}>
                    <legend>Agent icon</legend>
                    <p>Choose an icon to identify this agent.</p>
                    <div className="agent-icon-options">{agentIcons.map((option) => <label className="agent-icon-choice" key={option.id} title={option.label}>
                      <input type="radio" name="agent-icon" value={option.id} checked={(agent.icon || 'bot') === option.id} onChange={() => updateAgent({ ...agent, icon: option.id })} />
                      <span className="agent-icon-choice-visual"><AgentIcon name={option.id} /></span><span className="sr-only">{option.label}</span>
                    </label>)}</div>
                  </fieldset>
                </div>
              </div>
            </section>
            <section className="agent-editor-panel" data-section="behavior" id={`${editorId}-panel-behavior`} role="tabpanel"
              aria-labelledby={`${editorId}-tab-behavior`} hidden={activeTab !== 'behavior'} tabIndex={0}>
              <div className="settings-section">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><Cpu size={17} /></span><div><h3>Instructions and model</h3><p>Set behavior and select a Foundry deployment.</p></div></div>
                <div className="settings-fields settings-fields-single">
                  <TextArea label="System prompt" isRequired isDisabled={saving} value={agent.systemPrompt} onChange={(systemPrompt) => updateAgent({ ...agent, systemPrompt })} width="100%" />
                  <Picker label="Model deployment" description="Select a text model configured by the AppHost." isRequired width="100%"
                    isDisabled={saving || deploymentsLoading || deploymentsError || deployments.length === 0}
                    selectedKey={deployments.includes(agent.deploymentName) ? agent.deploymentName : null}
                    onSelectionChange={(key) => { if (typeof key === 'string' && deployments.includes(key)) updateAgent({ ...agent, deploymentName: key }) }}>
                    {deployments.map((name) => <Item key={name}>{name}</Item>)}
                  </Picker>
                  {deploymentsLoading ? <LoadingState className="deployment-note" label="Loading model deployments…" /> : deploymentsError ? <div className="deployment-notice" role="alert"><span>Could not load model deployments.</span><WorkspaceButton variant="ghost" onClick={() => setDeploymentsAttempt((attempt) => attempt + 1)}>Retry</WorkspaceButton></div> : deployments.length === 0 ? <p className="deployment-note" role="status">No agent model deployments are configured by the host.</p> : !deployments.includes(agent.deploymentName) && <p className="deployment-note" role="status">The current deployment “{agent.deploymentName}” is unavailable. Select an available deployment before saving.</p>}
                </div>
              </div>
              <div className="settings-section">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><Layers size={17} /></span><div><h3>Greeting responses</h3><p>Choose how this agent handles simple greetings.</p></div></div>
                <div className="middleware-row"><div><strong>Respond locally</strong><p>Answer simple greetings without calling the model.</p></div><Switch aria-label="Respond to simple greetings locally" isDisabled={saving} isSelected={agent.useGreetingMiddleware} onChange={(useGreetingMiddleware) => updateAgent({ ...agent, useGreetingMiddleware })} /></div>
              </div>
            </section>
            <section className="agent-editor-panel" data-section="tools" id={`${editorId}-panel-tools`} role="tabpanel"
              aria-labelledby={`${editorId}-tab-tools`} hidden={activeTab !== 'tools'} tabIndex={0}>
              <div className="settings-section settings-options">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><Wrench size={17} /></span><div><h3>Capabilities</h3><p>Choose what this agent can do.</p></div></div>
                <div className="capabilities-list">
                  <div className="capability-card"><Checkbox isDisabled={saving || agent.kind === 'router'} isSelected={agent.useMcpTools} onChange={(useMcpTools) => updateAgent({ ...agent, useMcpTools })}>Enable MCP tools</Checkbox><p>{agent.kind === 'router' ? 'Tools are not available for the router.' : 'Allow MCP tools in this conversation mode.'}</p></div>
                  {agent.kind !== 'router' && agent.useMcpTools && <McpToolPicker mode={agent.mode} value={agent.allowedMcpTools}
                    tools={mcpTools} loading={mcpToolsLoading} error={mcpToolsError} disabled={saving}
                    onChange={(allowedMcpTools) => updateAgent({ ...agent, allowedMcpTools })}
                    onRetry={() => {
                      setMcpToolsLoading(true)
                      setMcpToolsError(false)
                      setMcpToolsAttempt((attempt) => attempt + 1)
                    }} />}
                  {agent.kind !== 'router' && agent.mode === 'personal' && <p className="mcp-tool-scope-note">This selection controls MCP functionalities. Personal web search keeps its separate configuration.</p>}
                </div>
              </div>
            </section>
            <section className="agent-editor-panel" data-section="access" id={`${editorId}-panel-access`} role="tabpanel"
              aria-labelledby={`${editorId}-tab-access`} hidden={activeTab !== 'access'} tabIndex={0}>
              <div className="settings-section">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><ShieldCheck size={17} /></span><div><h3>Access</h3><p>Choose who can use this agent.</p></div></div>
                <div className="settings-fields settings-fields-single">
                  <Picker label="Agent access" width="100%" selectedKey={agent.access ?? 'all'} isDisabled={saving} onSelectionChange={(key) => { if (key === 'all' || key === 'groups') updateAgent({ ...agent, access: key, allowedGroupIds: key === 'all' ? [] : agent.allowedGroupIds }) }}>
                    <Item key="all">All users</Item>
                    <Item key="groups">Specific Microsoft Entra groups</Item>
                  </Picker>
                  {agent.access === 'groups' && <GroupPicker key={agent.id} value={agent.allowedGroupIds ?? []} disabled={saving} onChange={(allowedGroupIds) => updateAgent({ ...agent, allowedGroupIds })} />}
                </div>
              </div>
            </section>
            <footer className="settings-actions agent-editor-actions">
              <div className="agent-save-state">
                {saving ? <LoadingState label="Saving agent settings…" /> : <span className="agent-draft-status">{hasChanges ? `Unsaved changes in ${changedTabs.size} ${changedTabs.size === 1 ? 'section' : 'sections'}` : 'All changes saved'}</span>}
                <p className="agent-save-feedback" role={saveError ? 'alert' : 'status'} data-error={saveError || undefined}>{saving ? '' : status}</p>
              </div>
              <div className="agent-editor-buttons">
                <WorkspaceButton variant="secondary" disabled={saving || !hasChanges} onClick={() => {
                  if (!originalAgent) return
                  setAgent({ ...originalAgent })
                  setStatus('Changes discarded.')
                  setSaveError(false)
                  requestAnimationFrame(() => document.getElementById(`${editorId}-tab-${activeTab}`)?.focus())
                }}>Discard changes</WorkspaceButton>
                <WorkspaceButton type="submit" variant="primary" disabled={saving || !hasChanges}><Save size={16} aria-hidden="true" />{saving ? 'Saving…' : 'Save all changes'}</WorkspaceButton>
              </div>
            </footer>
          </form>
        </>
      ) : (
        <>
          <AdminChatSettings adminFetch={adminFetch} onDirtyChange={setChatDirty} onSavingChange={setChatSaving} />
          <div className="agents-heading">
            <div><h3 id="agents-title">Agents</h3><p>Choose an agent to view or edit its settings.</p></div>
            {!agentsLoading && <span className="agents-count">{agents.length} {agents.length === 1 ? 'agent' : 'agents'}</span>}
          </div>
          <p className="settings-status" role="status">{status}</p>
          {agentsLoading && <LoadingState variant="panel" label="Loading agents…" />}
          {agentsError && <WorkspaceButton onClick={() => void openAgents()}>Retry agents</WorkspaceButton>}
          {!agentsLoading && !agentsError && groups.map((group) => <section className="admin-agent-group" data-agent-mode={group.id === 'shared' ? 'both' : group.id} key={group.id} aria-labelledby={`agent-group-${group.id}`}>
            <div className="admin-agent-group-heading"><span className="settings-section-icon" aria-hidden="true"><group.icon size={17} /></span><div><h4 id={`agent-group-${group.id}`}>{group.title}</h4><p>{group.description}</p></div><span className="agents-count">{group.items.length}</span></div>
            {group.items.length === 0 && <p className="admin-group-empty">No agents in this group.</p>}
          <div className="agent-grid">
            {group.items.map((item) => (
              <button className="agent-card" id={`${editorId}-agent-${item.id}`} data-agent-mode={item.mode} type="button" key={item.id} disabled={chatSaving} onClick={() => {
                if (chatDirty && !window.confirm('Discard unsaved chat settings?')) return
                setChatDirty(false)
                setAgent({ ...item })
                setActiveTab('general')
                setSaveError(false)
                requestAnimationFrame(() => document.getElementById(`${editorId}-tab-general`)?.focus())
                setStatus('')
              }}>
                <span className="agent-card-top"><span className="agent-icon"><AgentIcon name={item.icon} /></span><ArrowUpRight size={17} aria-hidden="true" /></span>
                <span className="agent-card-name">{item.name}</span>
                <span className="agent-card-description">{item.description}</span>
                <span className="agent-card-meta"><span>{item.kind}</span><span className="agent-card-mode">{item.mode === 'both' ? <GitBranch size={13} aria-hidden="true" /> : item.mode === 'work' ? <BriefcaseBusiness size={13} aria-hidden="true" /> : <UserRound size={13} aria-hidden="true" />}{item.mode === 'both' ? 'Work & Personal' : item.mode}</span><span className={item.enabled ? 'agent-enabled' : 'agent-disabled'}>{item.enabled ? 'Enabled' : 'Disabled'}</span></span>
              </button>
            ))}
          </div>
          </section>)}
        </>
      )}
    </section>
  )
}
