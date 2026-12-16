import { getGraphGroupsToken } from '../profile/identity'

export type DirectoryGroup = { id: string; displayName: string }
export class GroupDirectoryError extends Error {
  readonly kind: 'consent' | 'forbidden' | 'unavailable'
  constructor(kind: GroupDirectoryError['kind'], message: string) { super(message); this.kind = kind }
}

const groupIdPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

async function listGroups(filter: string, signal: AbortSignal) {
  let token = await getGraphGroupsToken()
  signal.throwIfAborted()
  if (!token) throw new GroupDirectoryError('consent', 'Connect Microsoft Graph to search your directory.')
  const parameters = new URLSearchParams({ '$filter': filter, '$select': 'id,displayName,securityEnabled', '$top': '20', '$count': 'true' })
  const request = () => fetch(`https://graph.microsoft.com/v1.0/groups?${parameters}`, {
    headers: { Authorization: `Bearer ${token}`, ConsistencyLevel: 'eventual' }, signal, cache: 'no-store',
  })
  let response = await request()
  // Retry this read once with a fresh token after a recent consent change.
  if (response.status === 401 || response.status === 403) {
    token = await getGraphGroupsToken(true)
    signal.throwIfAborted()
    if (!token) throw new GroupDirectoryError('consent', 'Reconnect Microsoft Graph to search groups.')
    response = await request()
  }
  if (response.status === 401) throw new GroupDirectoryError('consent', 'Reconnect Microsoft Graph to search groups.')
  if (response.status === 403) {
    const body: unknown = await response.json().catch(() => null)
    const error = body && typeof body === 'object' && 'error' in body ? body.error : null
    const code = error && typeof error === 'object' && 'code' in error && typeof error.code === 'string' && /^[a-z0-9_]+$/i.test(error.code) ? error.code : 'Forbidden'
    const requestId = response.headers.get('request-id')
    const reference = requestId && /^[a-z0-9-]+$/i.test(requestId) ? ` Request ID: ${requestId}.` : ''
    throw new GroupDirectoryError('forbidden', `Microsoft Graph denied group lookup (${code}). Security group search requires delegated GroupMember.Read.All. Verify this permission on the web application, tenant administrator consent, and directory access policies.${reference}`)
  }
  if (response.status === 429) throw new GroupDirectoryError('unavailable', 'Microsoft Graph is busy. Wait a moment, then retry.')
  if (!response.ok) throw new GroupDirectoryError('unavailable', 'Unable to load directory groups. Please retry.')
  const data = await response.json() as { value?: unknown; '@odata.nextLink'?: unknown }
  if (!Array.isArray(data.value)) throw new GroupDirectoryError('unavailable', 'The directory returned an invalid response.')
  const groups: DirectoryGroup[] = []
  for (const item of data.value as unknown[]) {
    if (!item || typeof item !== 'object') continue
    const group = item as Record<string, unknown>
    if (typeof group.id === 'string' && groupIdPattern.test(group.id) && typeof group.securityEnabled !== 'boolean')
      throw new GroupDirectoryError('forbidden', 'Microsoft Graph did not return the security group type. Connect the directory with delegated GroupMember.Read.All after tenant administrator consent.')
    if (typeof group.id === 'string' && groupIdPattern.test(group.id) && group.securityEnabled === true)
      groups.push({ id: group.id.toLowerCase(), displayName: typeof group.displayName === 'string' && group.displayName.trim() ? group.displayName : 'Unnamed security group' })
  }
  return { groups, hasMore: typeof data['@odata.nextLink'] === 'string' }
}

export function searchDirectoryGroups(query: string, signal: AbortSignal) {
  const text = query.trim().slice(0, 120)
  // Escape OData literals before URL encoding; input cannot add filter clauses.
  const filter = groupIdPattern.test(text) ? `id eq '${text}'` : `startswith(displayName,'${text.replaceAll("'", "''")}')`
  return listGroups(`securityEnabled eq true and (${filter})`, signal)
}

export async function resolveDirectoryGroups(ids: string[], signal: AbortSignal) {
  const validIds = [...new Set(ids.filter((id) => groupIdPattern.test(id)).map((id) => id.toLowerCase()))]
  const groups: DirectoryGroup[] = []
  for (let offset = 0; offset < validIds.length; offset += 20) {
    const filter = validIds.slice(offset, offset + 20).map((id) => `id eq '${id}'`).join(' or ')
    groups.push(...(await listGroups(`securityEnabled eq true and (${filter})`, signal)).groups)
  }
  return groups
}
