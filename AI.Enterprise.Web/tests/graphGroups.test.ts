import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { getGraphGroupsToken } from '../src/features/profile/identity'
import { resolveDirectoryGroups, searchDirectoryGroups } from '../src/features/agents/graphGroups'

vi.mock('../src/features/profile/identity', () => ({ getGraphGroupsToken: vi.fn() }))

const id = '11111111-1111-4111-8111-111111111111'
const token = vi.mocked(getGraphGroupsToken)
const network = vi.fn<typeof fetch>()
const reply = (body: unknown, status = 200, headers?: HeadersInit) =>
  new Response(JSON.stringify(body), { status, headers })
const signal = () => new AbortController().signal

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', network)
  token.mockResolvedValue('test-token')
})
afterEach(() => vi.unstubAllGlobals())

describe('security group autocomplete', () => {
  it('escapes OData literals and keeps requests on the fixed Graph endpoint', async () => {
    network.mockResolvedValue(reply({ value: [] }))
    await searchDirectoryGroups("  O'Brien  ", signal())
    const url = new URL(String(network.mock.calls[0][0]))
    expect(url.origin + url.pathname).toBe('https://graph.microsoft.com/v1.0/groups')
    expect(url.searchParams.get('$filter')).toBe("securityEnabled eq true and (startswith(displayName,'O''Brien'))")
    expect(url.searchParams.get('$select')).toBe('id,displayName,securityEnabled')
    expect(url.searchParams.get('$top')).toBe('20')
  })

  it('uses exact matching for pasted group IDs', async () => {
    network.mockResolvedValue(reply({ value: [] }))
    await searchDirectoryGroups(id, signal())
    expect(new URL(String(network.mock.calls[0][0])).searchParams.get('$filter')).toBe(`securityEnabled eq true and (id eq '${id}')`)
  })

  it('returns only valid security groups and marks additional results', async () => {
    network.mockResolvedValue(reply({ value: [
      { id, displayName: 'Engineering', securityEnabled: true },
      { id, displayName: 'Distribution list', securityEnabled: false },
      { id: 'invalid', displayName: 'Invalid', securityEnabled: true },
      null,
    ], '@odata.nextLink': 'https://graph.microsoft.com/v1.0/groups?$skiptoken=next' }))
    await expect(searchDirectoryGroups('En', signal())).resolves.toEqual({
      groups: [{ id, displayName: 'Engineering' }], hasMore: true,
    })
    expect(network).toHaveBeenCalledTimes(1)
  })

  it('does not silently hide groups when Graph withholds securityEnabled', async () => {
    // Regression: Group.ReadBasic.All returned names but securityEnabled was null.
    network.mockResolvedValue(reply({ value: [{ id, displayName: 'Engineering', securityEnabled: null }] }))
    await expect(searchDirectoryGroups('En', signal())).rejects.toMatchObject({
      kind: 'forbidden', message: expect.stringContaining('GroupMember.Read.All'),
    })
  })

  it('requests connection before sending a request when no token is available', async () => {
    token.mockResolvedValue(null)
    await expect(searchDirectoryGroups('En', signal())).rejects.toMatchObject({ kind: 'consent' })
    expect(network).not.toHaveBeenCalled()
  })

  it.each([401, 403])('refreshes credentials once after HTTP %s', async (status) => {
    token.mockResolvedValueOnce('old-token').mockResolvedValueOnce('fresh-token')
    network.mockResolvedValueOnce(reply({}, status)).mockResolvedValueOnce(reply({ value: [] }))
    await expect(searchDirectoryGroups('En', signal())).resolves.toEqual({ groups: [], hasMore: false })
    expect(token.mock.calls).toEqual([[], [true]])
    expect(network.mock.calls[1][1]?.headers).toMatchObject({ Authorization: 'Bearer fresh-token' })
  })

  it('reports persistent denial without exposing the Graph payload or retrying indefinitely', async () => {
    network.mockImplementation(async () => reply({ error: {
      code: 'Authorization_RequestDenied', message: 'Sensitive directory details',
    } }, 403, { 'request-id': id }))
    const error = await searchDirectoryGroups('En', signal()).catch((value: unknown) => value)
    expect(error).toMatchObject({ kind: 'forbidden', message: expect.stringContaining(id) })
    expect((error as Error).message).not.toContain('Sensitive directory details')
    expect((error as Error).message).toContain('GroupMember.Read.All')
    expect(network).toHaveBeenCalledTimes(2)
  })

  it('requires reconnection when the refreshed token is unavailable', async () => {
    token.mockResolvedValueOnce('old-token').mockResolvedValueOnce(null)
    network.mockResolvedValue(reply({}, 401))
    await expect(searchDirectoryGroups('En', signal())).rejects.toMatchObject({ kind: 'consent' })
    expect(network).toHaveBeenCalledTimes(1)
  })

  it('reports throttling without automatic retry loops', async () => {
    network.mockResolvedValue(reply({}, 429))
    await expect(searchDirectoryGroups('En', signal())).rejects.toMatchObject({
      kind: 'unavailable', message: expect.stringContaining('busy'),
    })
    expect(network).toHaveBeenCalledTimes(1)
  })

  it('rejects malformed result collections', async () => {
    network.mockResolvedValue(reply({ value: {} }))
    await expect(searchDirectoryGroups('En', signal())).rejects.toMatchObject({ kind: 'unavailable' })
  })

  it('does not issue a request if cancelled while acquiring a token', async () => {
    const controller = new AbortController()
    token.mockImplementation(async () => { controller.abort(); return 'test-token' })
    await expect(searchDirectoryGroups('En', controller.signal)).rejects.toMatchObject({ name: 'AbortError' })
    expect(network).not.toHaveBeenCalled()
  })

  it('passes cancellation through to the network request', async () => {
    const controller = new AbortController()
    network.mockResolvedValue(reply({ value: [] }))
    await searchDirectoryGroups('En', controller.signal)
    expect(network.mock.calls[0][1]?.signal).toBe(controller.signal)
  })

  it('resolves saved IDs in bounded batches, ignoring invalid and duplicate IDs', async () => {
    const ids = Array.from({ length: 21 }, (_, index) => `abcdefab-1111-4111-8111-${String(index).padStart(12, '0')}`)
    network.mockResolvedValueOnce(reply({ value: ids.slice(0, 20).map((id) => ({ id, securityEnabled: true })) }))
      .mockResolvedValueOnce(reply({ value: [{ id: ids[20], displayName: 'Last group', securityEnabled: true }] }))
    const groups = await resolveDirectoryGroups([...ids, ids[0].toUpperCase(), 'invalid'], signal())
    expect(groups).toHaveLength(21)
    expect(network).toHaveBeenCalledTimes(2)
    const filters = network.mock.calls.map(([url]) => new URL(String(url)).searchParams.get('$filter')!)
    expect(filters[0].match(/id eq/g)).toHaveLength(20)
    expect(filters[1].match(/id eq/g)).toHaveLength(1)
    expect(filters.join()).not.toContain('invalid')
    expect(groups[0]).toEqual({ id: ids[0], displayName: 'Unnamed security group' })
  })
})
