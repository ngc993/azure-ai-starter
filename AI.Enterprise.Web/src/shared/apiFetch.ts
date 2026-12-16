import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { getApiToken } from '../features/profile/identity'

export async function apiFetch(path: string, init: RequestInit = {}): Promise<Response> {
  if (!path.startsWith('/api/') || path.startsWith('//')) throw new Error('Invalid API path.')
  let token: string | null
  try { token = await getApiToken() }
  catch (error) {
    if (error instanceof InteractionRequiredAuthError) window.dispatchEvent(new Event('api-authorization-required'))
    throw error
  }
  if (!token) throw new Error('Your session is unavailable. Sign in again.')
  const headers = new Headers(init.headers)
  headers.set('Authorization', `Bearer ${token}`)
  const response = await fetch(path, { ...init, headers, cache: 'no-store' })
  if (response.status === 401) window.dispatchEvent(new Event('api-authorization-required'))
  return response
}
