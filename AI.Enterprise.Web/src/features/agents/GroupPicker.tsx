import { useEffect, useState } from 'react'
import { ComboBox, Item, Text } from '@adobe/react-spectrum'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { ShieldCheck, X } from 'lucide-react'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { authorizeGraphGroups } from '../profile/identity'
import { GroupDirectoryError, resolveDirectoryGroups, searchDirectoryGroups, type DirectoryGroup } from './graphGroups'

type Props = { value: string[]; onChange: (ids: string[]) => void; disabled: boolean }
type DirectoryIssue = { message: string; connect: boolean }

function describeError(error: unknown): DirectoryIssue {
  if (error instanceof InteractionRequiredAuthError || (error instanceof GroupDirectoryError && error.kind === 'consent'))
    return { message: 'Connect Microsoft Graph to search security groups. Tenant administrator consent is required.', connect: true }
  return { message: error instanceof Error ? error.message : 'Unable to load groups. Please retry.', connect: error instanceof GroupDirectoryError && error.kind === 'forbidden' }
}

function describeConnectionError(error: unknown): DirectoryIssue {
  const details = error && typeof error === 'object' ? error as Record<string, unknown> : {}
  const code = typeof details.errorCode === 'string' && /^[a-z0-9_]+$/i.test(details.errorCode) ? details.errorCode : 'connection_failed'
  const correlation = typeof details.correlationId === 'string' && /^[a-z0-9-]+$/i.test(details.correlationId) ? ` Correlation ID: ${details.correlationId}.` : ''
  const message = code === 'user_cancelled' ? 'Directory connection was cancelled. Your agent settings have been kept.'
    : code === 'popup_window_error' || code === 'empty_window_error' ? 'The sign-in popup could not open. Allow popups for this workspace and retry.'
    : code === 'interaction_in_progress' ? 'Finish the existing Microsoft sign-in interaction, then retry.'
    : 'Microsoft sign-in did not complete directory authorization. Verify tenant administrator consent on the web application.'
  return { message: `${message} (${code}).${correlation}`, connect: true }
}

export function GroupPicker({ value, onChange, disabled }: Props) {
  const [query, setQuery] = useState('')
  const [results, setResults] = useState<DirectoryGroup[]>([])
  const [names, setNames] = useState<Record<string, DirectoryGroup>>({})
  const [loading, setLoading] = useState(false)
  const [resolving, setResolving] = useState(false)
  const [searched, setSearched] = useState(false)
  const [hasMore, setHasMore] = useState(false)
  const [searchIssue, setSearchIssue] = useState<DirectoryIssue | null>(null)
  const [resolveIssue, setResolveIssue] = useState<DirectoryIssue | null>(null)
  const [connectionIssue, setConnectionIssue] = useState<DirectoryIssue | null>(null)
  const [connecting, setConnecting] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const ids = [...new Set(value.map((id) => id.toLowerCase()))]
  const selectionKey = ids.join(',')
  const selectionFull = ids.length >= 100

  function remember(groups: DirectoryGroup[]) {
    setNames((current) => ({ ...current, ...Object.fromEntries(groups.map((group) => [group.id, group])) }))
  }

  useEffect(() => {
    const controller = new AbortController()
    const selectedIds = selectionKey ? selectionKey.split(',') : []
    setResolveIssue(null)
    if (!selectedIds.length) { setResolving(false); return () => controller.abort() }
    setResolving(true)
    resolveDirectoryGroups(selectedIds, controller.signal).then((groups) => {
      if (!controller.signal.aborted) { remember(groups); setResolving(false) }
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) { setResolveIssue(describeError(error)); setResolving(false) }
    })
    return () => controller.abort()
  }, [selectionKey, attempt])

  useEffect(() => {
    const controller = new AbortController()
    setResults([])
    setSearched(false)
    setSearchIssue(null)
    setHasMore(false)
    if (query.trim().length < 2 || disabled || connecting || connectionIssue || selectionFull) { setLoading(false); return () => controller.abort() }
    setLoading(true)
    const timer = setTimeout(() => {
      searchDirectoryGroups(query, controller.signal).then((page) => {
        if (!controller.signal.aborted) { setResults(page.groups); remember(page.groups); setHasMore(page.hasMore); setSearched(true); setLoading(false) }
      }).catch((error: unknown) => {
        if (!controller.signal.aborted) { setSearchIssue(describeError(error)); setLoading(false) }
      })
    }, 300)
    return () => { clearTimeout(timer); controller.abort() }
  }, [query, attempt, disabled, connecting, connectionIssue, selectionFull])

  async function connect() {
    if (connecting) return
    setConnecting(true)
    setConnectionIssue(null)
    try { await authorizeGraphGroups(); setSearchIssue(null); setResolveIssue(null); setAttempt((current) => current + 1) }
    catch (error) { setConnectionIssue(describeConnectionError(error)) }
    finally { setConnecting(false) }
  }

  const available = results.filter((group) => !ids.includes(group.id))
  const issue = connectionIssue ?? searchIssue ?? resolveIssue
  return <div className="group-picker">
    <ComboBox label="Security groups" description="Search by group name or paste a group ID. Select one or more groups; membership in any selected group grants access."
      placeholder={selectionFull ? 'Maximum of 100 groups selected' : 'Search Microsoft Entra groups…'} inputValue={query}
      onInputChange={(text) => setQuery(text.slice(0, 120))} selectedKey={null} items={available} width="100%"
      menuTrigger="input" loadingState={loading ? 'loading' : 'idle'} isDisabled={disabled || connecting || selectionFull}
      onSelectionChange={(key) => {
        if (typeof key !== 'string' || disabled || connecting || selectionFull || ids.includes(key)) return
        const group = results.find((item) => item.id === key)
        if (!group) return
        remember([group]); onChange([...ids, group.id]); setQuery(''); setResults([])
      }}>
      {(group) => <Item key={group.id} textValue={group.displayName}><Text>{group.displayName}</Text><Text slot="description">{group.id}</Text></Item>}
    </ComboBox>
    {ids.length > 0 && <ul className="selected-groups" aria-label="Selected security groups">{ids.map((id) => <li key={id}>
      <ShieldCheck size={16} aria-hidden="true" />
      <div><strong>{names[id]?.displayName ?? (resolving ? 'Loading group name…' : 'Group name unavailable')}</strong><span>{id}</span></div>
      <Button variant="ghost" size="icon" disabled={disabled || connecting} aria-label={`Remove ${names[id]?.displayName ?? id}`} onClick={() => onChange(ids.filter((item) => item !== id))}><X size={15} aria-hidden="true" /></Button>
    </li>)}</ul>}
    <div className="group-picker-status" aria-live="polite">
      {loading ? <LoadingState label="Searching directory…" /> : searched && !searchIssue && <p>{available.length ? `${available.length} matching groups. Choose a result to add it.` : results.length ? 'All matching groups are already selected.' : 'No matching security groups.'}{hasMore && ' Refine the name to find more groups.'}</p>}
      {!loading && !searched && query.trim().length < 2 && <p>{ids.length ? `${ids.length} of 100 groups selected.` : 'Type at least two characters to search. Select at least one group before saving.'}</p>}
      {ids.length > 0 && !resolving && ids.some((id) => !names[id]) && <p>Unresolved groups keep their saved IDs and access rules. Remove a group only if you intend to revoke its access.</p>}
    </div>
    {issue && <div className="group-picker-notice"><p role="alert">{issue.message}</p><Button disabled={disabled || connecting} onClick={() => { if (issue.connect) void connect(); else setAttempt((current) => current + 1) }}>{connecting ? 'Connecting…' : issue.connect ? 'Connect directory' : 'Retry'}</Button></div>}
  </div>
}
