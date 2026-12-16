import { afterEach, beforeEach, expect, it, vi } from 'vitest'

const msal = vi.hoisted(() => ({
  initialize: vi.fn(), handleRedirectPromise: vi.fn(), getActiveAccount: vi.fn(),
  acquireTokenSilent: vi.fn(), acquireTokenPopup: vi.fn(),
}))
vi.mock('@azure/msal-browser', () => ({
  PublicClientApplication: vi.fn(function () { return msal }),
}))

const account = { homeAccountId: 'test-account' }
beforeEach(() => {
  vi.resetModules()
  vi.resetAllMocks()
  vi.stubGlobal('window', { location: { origin: 'http://localhost:5173' } })
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({
    clientId: '11111111-1111-4111-8111-111111111111',
    tenantId: '22222222-2222-4222-8222-222222222222', apiScope: 'api://test/access_as_user',
  }))))
  msal.getActiveAccount.mockReturnValue(account)
  msal.acquireTokenSilent.mockResolvedValue({ accessToken: 'test-token' })
})
afterEach(() => vi.unstubAllGlobals())

it('requests GroupMember.Read.All for silent group lookup and forced refresh', async () => {
  const { getGraphGroupsToken } = await import('../src/features/profile/identity')
  await expect(getGraphGroupsToken()).resolves.toBe('test-token')
  await getGraphGroupsToken(true)
  expect(msal.acquireTokenSilent.mock.calls.map(([request]) => request)).toEqual([
    { account, scopes: ['GroupMember.Read.All'], forceRefresh: false },
    { account, scopes: ['GroupMember.Read.All'], forceRefresh: true },
  ])
})

it('requests the same group scope during explicit popup authorization', async () => {
  const { authorizeGraphGroups } = await import('../src/features/profile/identity')
  await authorizeGraphGroups()
  expect(msal.acquireTokenPopup).toHaveBeenCalledWith({ account, scopes: ['GroupMember.Read.All'] })
})

it('keeps ordinary profile access on User.Read', async () => {
  const { getGraphToken } = await import('../src/features/profile/identity')
  await getGraphToken()
  expect(msal.acquireTokenSilent).toHaveBeenCalledWith({ account, scopes: ['User.Read'] })
})
