import { useCallback, useEffect, useState } from 'react'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { adminIdentityConfigured, authorizeAdmin, getAdminToken, initializeIdentity } from './identity'

type AccessState = 'checking' | 'allowed' | 'denied' | 'consent' | 'unavailable' | 'signed-out' | 'error'

export function useAdminAccess() {
  const [state, setState] = useState<AccessState>('checking')

  const refresh = useCallback(async () => {
    setState('checking')
    try {
      const account = await initializeIdentity()
      if (!adminIdentityConfigured) { setState('unavailable'); return }
      if (!account) { setState('signed-out'); return }
      const token = await getAdminToken()
      if (!token) { setState('signed-out'); return }
      const response = await fetch('/api/agents/admin-access', { headers: { Authorization: `Bearer ${token}` }, cache: 'no-store' })
      setState(response.ok ? 'allowed' : response.status === 401 || response.status === 403 ? 'denied' : 'error')
    } catch (error) {
      setState(error instanceof InteractionRequiredAuthError ? 'consent' : 'error')
    }
  }, [])

  useEffect(() => { void refresh() }, [refresh])

  const adminFetch = useCallback(async (url: string, init?: RequestInit) => {
    let token: string | null
    try { token = await getAdminToken() }
    catch (error) {
      if (error instanceof InteractionRequiredAuthError) setState('consent')
      throw error
    }
    if (!token) { setState('signed-out'); throw new Error('Sign in to access administration.') }
    const headers = new Headers(init?.headers)
    headers.set('Authorization', `Bearer ${token}`)
    const response = await fetch(url, { ...init, headers })
    if (response.status === 401 || response.status === 403) setState('denied')
    return response
  }, [])

  const authorize = useCallback(async () => {
    try { await authorizeAdmin() } catch { setState('error') }
  }, [])

  return { state, refresh, authorize, adminFetch }
}
