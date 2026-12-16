import { useEffect, useState, type ReactNode } from 'react'
import { ArrowRight, ShieldCheck } from 'lucide-react'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import { brandTokens } from '../../shared/ui/brand'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { authorizeApi, getApiToken, identityConfigured, initializeIdentity, signIn } from './identity'
import './authentication.css'

type GateState = 'loading' | 'signed-out' | 'signed-in' | 'consent' | 'unavailable' | 'error' | 'redirecting'

export function AuthenticationGate({ children }: { children: ReactNode }) {
  const [state, setState] = useState<GateState>('loading')

  useEffect(() => {
    let active = true
    // Remove history cached by older versions before any account enters the workspace.
    try { for (const kind of ['text', 'voice']) for (const mode of ['work', 'personal']) localStorage.removeItem(`ai-enterprise:conversations:v1:${kind}:${mode}`) } catch { /* Storage is optional. */ }
    initializeIdentity().then(async (account) => {
      if (!account) { if (active) setState(identityConfigured ? 'signed-out' : 'unavailable'); return }
      const token = await getApiToken()
      if (active) setState(token ? 'signed-in' : 'unavailable')
    }).catch((error: unknown) => {
      if (active) setState(error instanceof InteractionRequiredAuthError ? 'consent' : 'error')
    })
    const requireConsent = () => setState('consent')
    window.addEventListener('api-authorization-required', requireConsent)
    return () => { active = false; window.removeEventListener('api-authorization-required', requireConsent) }
  }, [])

  async function beginSignIn() {
    setState('redirecting')
    try { await signIn() }
    catch { setState('error') }
  }

  if (state === 'signed-in') return <>{children}</>

  return (
    <main className="app-shell authentication-shell" style={brandTokens}>
      <section className="authentication-card" aria-labelledby="authentication-title">
        <div className="authentication-brand"><span aria-hidden="true">✳</span> AI Enterprise</div>
        <div className="authentication-icon" aria-hidden="true"><ShieldCheck size={24} /></div>
        <h1 id="authentication-title">Your AI workspace</h1>
        {state === 'loading' && <LoadingState label="Checking your Microsoft account…" />}
        {state === 'redirecting' && <LoadingState label="Taking you to Microsoft sign-in…" />}
        {state === 'signed-out' && <>
          <p>Sign in with your Microsoft work account to continue.</p>
          <Button variant="primary" className="authentication-action" onClick={() => void beginSignIn()}>Sign in with Microsoft <ArrowRight size={16} aria-hidden="true" /></Button>
        </>}
        {state === 'consent' && <>
          <p>Allow access to your private conversations to continue.</p>
          <Button variant="primary" className="authentication-action" onClick={() => { setState('redirecting'); void authorizeApi().catch(() => setState('error')) }}>Continue with Microsoft <ArrowRight size={16} aria-hidden="true" /></Button>
        </>}
        {state === 'unavailable' && <>
          <p role="alert">Microsoft sign-in is not configured. Contact your workspace administrator.</p>
          <Button className="authentication-action" onClick={() => window.location.reload()}>Try again</Button>
        </>}
        {state === 'error' && <>
          <p role="alert">We couldn’t complete sign-in. Please try again.</p>
          <Button className="authentication-action" onClick={() => window.location.reload()}>Try again</Button>
        </>}
      </section>
    </main>
  )
}
