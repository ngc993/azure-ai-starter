import './agents.css'
import { useEffect, useState, type FormEvent } from 'react'
import { createPortal } from 'react-dom'
import { Checkbox, Item, Picker, Switch, TextArea, TextField } from '@adobe/react-spectrum'
import { ArrowLeft, ArrowUpRight, Bot, BriefcaseBusiness, Cpu, GitBranch, Layers, Save, ShieldCheck, UserRound, Wrench } from 'lucide-react'
import { Button as WorkspaceButton } from '../../shared/ui/Button'
import { AgentIcon, agentIcons } from '../../shared/ui/AgentIcon'
import { LoadingState } from '../../shared/ui/LoadingState'
import { AdminChatSettings } from './AdminChatSettings'
import { GroupPicker } from './GroupPicker'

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
}

export function AgentSettings({ headerSlot, adminFetch, onDirtyChange, onSavingChange }: { headerSlot: HTMLElement | null; adminFetch: (url: string, init?: RequestInit) => Promise<Response>; onDirtyChange: (dirty: boolean) => void; onSavingChange: (saving: boolean) => void }) {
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

  async function openAgents() {
    setAgentsLoading(true)
    setAgentsError(false)
    setStatus('')
    try {
      const response = await adminFetch('/api/agents')
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const data: Agent[] = await response.json()
      setAgents(data)
      setStatus(data.length ? '' : 'No agents found.')
    } catch (error) {
      setAgentsError(true)
      setAgent(null)
      setStatus(`Error: ${String(error)}`)
    } finally { setAgentsLoading(false) }
  }

  async function saveAgent(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!agent) return
    if (!deployments.includes(agent.deploymentName)) {
      setStatus('Choose a model deployment available for agents.')
      return
    }
    const groupIds = (agent.allowedGroupIds ?? []).map((id) => id.trim()).filter(Boolean)
    const groupIdPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
    if ((agent.access === 'groups' && !groupIds.length) || groupIds.length > 100 || groupIds.some((id) => !groupIdPattern.test(id))) {
      setStatus('Select between 1 and 100 Microsoft Entra security groups before saving.')
      return
    }
    const savedAgent = { ...agent, allowedGroupIds: [...new Set(groupIds.map((id) => id.toLowerCase()))] }
    setSaving(true)
    setStatus('Saving...')
    try {
      const response = await adminFetch(`/api/agents/${encodeURIComponent(agent.id)}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(savedAgent),
      })
      if (response.status === 409) throw new Error('The agent was changed by another administrator. Reload and try again.')
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      setAgent(savedAgent)
      setAgents((current) => current.map((item) => item.id === agent.id ? savedAgent : item))
      setStatus('Agent settings saved.')
    } catch (error) {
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

  const originalAgent = agent ? agents.find((item) => item.id === agent.id) : undefined
  const hasChanges = !!agent && !!originalAgent && JSON.stringify(originalAgent) !== JSON.stringify(agent)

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
  }

  return (
    <section className="agents-section" data-agent-mode={agent?.mode} aria-labelledby="agents-title">
      {agent ? (
        <>
          {headerSlot && createPortal(
            <WorkspaceButton variant="ghost" size="icon" aria-label="Back to all agents" title="Back to all agents" disabled={saving} onClick={() => {
              if (hasChanges && !window.confirm('Discard unsaved changes?')) return
              setAgent(null)
              setStatus('')
            }}><ArrowLeft size={16} aria-hidden="true" /></WorkspaceButton>, headerSlot)}
          <div className="agent-detail-heading">
            <span className="agent-icon"><AgentIcon name={agent.icon} /></span>
            <div><p className="agent-detail-label">{agent.kind === 'router' ? 'ROUTING AGENT' : 'SPECIALIST AGENT'}</p><h3 id="agents-title">{agent.name}</h3><p>Manage instructions, tools and middleware.</p><span className="agent-card-mode agent-detail-mode">{agent.mode === 'both' ? <GitBranch size={13} aria-hidden="true" /> : agent.mode === 'work' ? <BriefcaseBusiness size={13} aria-hidden="true" /> : <UserRound size={13} aria-hidden="true" />}{agent.mode === 'both' ? 'Work & Personal' : agent.mode === 'work' ? 'Work' : 'Personal'}</span></div>
            <Switch isDisabled={saving} isSelected={agent.enabled} onChange={(enabled) => updateAgent({ ...agent, enabled })}>Enabled</Switch>
          </div>
          {saving ? <LoadingState className="settings-status" label="Saving agent settings…" /> : <p className="settings-status" role="status">{status}</p>}
            <form onSubmit={saveAgent}>
              <div className="settings-section">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><UserRound size={17} /></span><div><h3>Agent profile</h3><p>Define how the router sees this agent.</p></div></div>
                <div className="settings-fields">
                  <TextField label="Name" isRequired isDisabled={saving} value={agent.name} onChange={(name) => updateAgent({ ...agent, name })} width="100%" />
                  <div className="agent-kind"><span>Type</span><strong>{agent.kind === 'router' ? <GitBranch size={15} aria-hidden="true" /> : <Bot size={15} aria-hidden="true" />}{agent.kind}</strong></div>
                  {agent.kind === 'router' ? <div className="agent-mode-note settings-field-wide"><GitBranch size={15} aria-hidden="true" /> This router is shared by Work and Personal.</div> : <div className="settings-field-wide"><Picker label="Conversation mode" description="This specialist is available only in the selected mode." isRequired isDisabled={saving} selectedKey={agent.mode} onSelectionChange={(key) => { if (key === 'work' || key === 'personal') updateAgent({ ...agent, mode: key }) }}><Item key="work">Work</Item><Item key="personal">Personal</Item></Picker></div>}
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
              <div className="settings-section settings-options">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><Wrench size={17} /></span><div><h3>Capabilities</h3><p>Choose what this agent can do.</p></div></div>
                <div className="capabilities-list">
                  <div className="capability-card"><Checkbox isDisabled={saving || agent.kind === 'router'} isSelected={agent.useMcpTools} onChange={(useMcpTools) => updateAgent({ ...agent, useMcpTools })}>Enable MCP tools</Checkbox><p>{agent.kind === 'router' ? 'Tools are not available for the router.' : 'Allow MCP tools in this conversation mode.'}</p></div>
                </div>
              </div>
              <div className="settings-section">
                <div className="settings-section-heading"><span className="settings-section-icon" aria-hidden="true"><Layers size={17} /></span><div><h3>Middleware</h3><p>Control the middleware enabled for this agent.</p></div></div>
                <div className="middleware-row"><div><strong>Greeting middleware</strong><p>Answer greetings locally before calling the model.</p></div><Switch aria-label="Enable greeting middleware" isDisabled={saving} isSelected={agent.useGreetingMiddleware} onChange={(useGreetingMiddleware) => updateAgent({ ...agent, useGreetingMiddleware })} /></div>
              </div>
              <div className="settings-actions"><span>{hasChanges ? 'You have unsaved changes.' : 'No unsaved changes.'}</span><WorkspaceButton type="submit" variant="primary" disabled={saving || !hasChanges || deploymentsLoading || deploymentsError || !deployments.includes(agent.deploymentName)}><Save size={16} aria-hidden="true" />{saving ? 'Saving…' : 'Save settings'}</WorkspaceButton></div>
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
              <button className="agent-card" data-agent-mode={item.mode} type="button" key={item.id} disabled={chatSaving} onClick={() => {
                if (chatDirty && !window.confirm('Discard unsaved chat settings?')) return
                setChatDirty(false)
                setAgent({ ...item })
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
