import { PublicClientApplication, type AccountInfo } from '@azure/msal-browser'

const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
let instance: PublicClientApplication | null = null
let apiScope: string | undefined
export let identityConfigured = false
export let adminIdentityConfigured = false
let initialization: Promise<AccountInfo | null> | undefined

export function initializeIdentity() {
  initialization ??= (async () => {
    let config: { clientId?: string; tenantId?: string; apiScope?: string } = {}
    try {
      const response = await fetch('/api/identity/config', { cache: 'no-store' })
      if (response.ok) config = await response.json() as typeof config
    } catch { /* Standalone builds may provide identity settings at build time. */ }
    const clientId = config.clientId || import.meta.env.VITE_ENTRA_CLIENT_ID as string | undefined
    const tenantId = config.tenantId || import.meta.env.VITE_ENTRA_TENANT_ID as string | undefined
    apiScope = config.apiScope || import.meta.env.VITE_ENTRA_API_SCOPE as string | undefined
    identityConfigured = !!clientId && !!tenantId && guid.test(clientId) && guid.test(tenantId)
    adminIdentityConfigured = identityConfigured && !!apiScope?.trim()
    if (!identityConfigured) return null
    instance = new PublicClientApplication({
      auth: { clientId: clientId!, authority: `https://login.microsoftonline.com/${tenantId}`, redirectUri: `${window.location.origin}/redirect.html` },
      cache: { cacheLocation: 'sessionStorage' },
    })
    await instance.initialize()
    const result = await instance.handleRedirectPromise()
    if (result?.account) instance.setActiveAccount(result.account)
    const active = instance.getActiveAccount()
    if (active) return active
    const accounts = instance.getAllAccounts()
    if (accounts.length !== 1) return null
    instance.setActiveAccount(accounts[0])
    return accounts[0]
  })().catch((error: unknown) => {
    initialization = undefined
    throw error
  })
  return initialization
}

export async function signIn() {
  await initializeIdentity()
  if (!instance) return
  await instance.loginRedirect({ scopes: ['openid', 'profile', ...(apiScope ? [apiScope] : [])], prompt: 'select_account' })
}

export async function signOut(account: AccountInfo) {
  await initializeIdentity()
  if (!instance) return
  await instance.logoutRedirect({ account, postLogoutRedirectUri: window.location.origin })
}

export async function getAdminToken() {
  const account = await initializeIdentity()
  if (!instance || !account || !adminIdentityConfigured) return null
  const result = await instance.acquireTokenSilent({ account, scopes: [apiScope!] })
  return result.accessToken
}

export async function authorizeAdmin() {
  const account = await initializeIdentity()
  if (!instance || !account || !adminIdentityConfigured) return
  await instance.acquireTokenRedirect({ account, scopes: [apiScope!] })
}

// Both administrators and regular users obtain the same delegated API scope.
export const getApiToken = getAdminToken
export const authorizeApi = authorizeAdmin

export async function getGraphToken() {
  const account = await initializeIdentity()
  if (!instance || !account) return null
  const result = await instance.acquireTokenSilent({ account, scopes: ['User.Read'] })
  return result.accessToken
}

export async function authorizeGraph() {
  const account = await initializeIdentity()
  if (!instance || !account) return
  await instance.acquireTokenRedirect({ account, scopes: ['User.Read'] })
}

const graphGroupScopes = ['GroupMember.Read.All']

export async function getGraphGroupsToken(forceRefresh = false) {
  const account = await initializeIdentity()
  if (!instance || !account) return null
  const result = await instance.acquireTokenSilent({ account, scopes: graphGroupScopes, forceRefresh })
  return result.accessToken
}

// Interactive consent is requested only from the admin picker's connect action.
// A popup preserves the current unsaved agent form.
export async function authorizeGraphGroups() {
  const account = await initializeIdentity()
  if (!instance || !account) throw new Error('Sign in before connecting the directory.')
  await instance.acquireTokenPopup({ account, scopes: graphGroupScopes })
}
