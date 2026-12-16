import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { authorizeApi, authorizeGraph, getApiToken, getGraphToken, initializeIdentity } from './identity'

type GraphUser = { displayName?: string | null; givenName?: string | null; mail?: string | null; userPrincipalName?: string | null; jobTitle?: string | null; department?: string | null; officeLocation?: string | null; city?: string | null; country?: string | null }
type ProfileState = 'loading' | 'ready' | 'consent' | 'error'
type PhotoState = ProfileState | 'saving'
type ProfileContextValue = { user: GraphUser | null; photoUrl: string | null; state: ProfileState; retry: () => void; authorize: () => Promise<void>; photoState: PhotoState; hasCustomPhoto: boolean; uploadPhoto: (file: File) => Promise<void>; removePhoto: () => Promise<void>; retryPhoto: () => void; authorizePhoto: () => Promise<void> }
const ProfileContext = createContext<ProfileContextValue | null>(null)

export function GraphProfileProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<GraphUser | null>(null)
  const [graphPhotoUrl, setGraphPhotoUrl] = useState<string | null>(null)
  const [customPhoto, setCustomPhoto] = useState<Blob | null>(null)
  const [customPhotoUrl, setCustomPhotoUrl] = useState<string | null>(null)
  const [photoState, setPhotoState] = useState<PhotoState>('loading')
  const [photoAttempt, setPhotoAttempt] = useState(0)
  const [state, setState] = useState<ProfileState>('loading')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    let photo: string | null = null
    async function load() {
      setState('loading')
      try {
        const account = await initializeIdentity()
        if (controller.signal.aborted) return
        if (account) setUser({ displayName: account.name, userPrincipalName: account.username })
        const token = await getGraphToken()
        if (!token) throw new Error('No signed-in account')
        const options: RequestInit = { headers: { Authorization: `Bearer ${token}` }, signal: controller.signal, cache: 'no-store' }
        const response = await fetch('https://graph.microsoft.com/v1.0/me?$select=displayName,givenName,mail,userPrincipalName,jobTitle,department,officeLocation,city,country', options)
        if (!response.ok) throw new Error('Profile unavailable')
        const data = await response.json() as GraphUser
        if (controller.signal.aborted) return
        setUser(data)
        setState('ready')
        try {
          const photoResponse = await fetch('https://graph.microsoft.com/v1.0/me/photo/$value', options)
          if (photoResponse.ok) {
            const blob = await photoResponse.blob()
            if (!controller.signal.aborted && blob.type.startsWith('image/')) {
              photo = URL.createObjectURL(blob)
              setGraphPhotoUrl(photo)
            }
          }
        } catch { /* A missing or unavailable photo does not prevent profile use. */ }
      } catch (error) {
        if (!controller.signal.aborted) setState(error instanceof InteractionRequiredAuthError ? 'consent' : 'error')
      }
    }
    setGraphPhotoUrl(null)
    void load()
    return () => { controller.abort(); if (photo) URL.revokeObjectURL(photo) }
  }, [attempt])

  useEffect(() => {
    if (!customPhoto) { setCustomPhotoUrl(null); return }
    const url = URL.createObjectURL(customPhoto)
    setCustomPhotoUrl(url)
    return () => URL.revokeObjectURL(url)
  }, [customPhoto])

  useEffect(() => {
    const controller = new AbortController()
    async function loadPhoto() {
      setPhotoState('loading')
      try {
        const token = await getApiToken()
        if (!token) throw new Error('Photo sync is unavailable.')
        const response = await fetch('/api/profile/photo', { headers: { Authorization: `Bearer ${token}` }, signal: controller.signal, cache: 'no-store' })
        if (response.status === 404) {
          if (!controller.signal.aborted) { setCustomPhoto(null); setPhotoState('ready') }
          return
        }
        if (!response.ok) throw new Error('Photo sync is unavailable.')
        const photo = await response.blob()
        if (!controller.signal.aborted) { setCustomPhoto(photo); setPhotoState('ready') }
      } catch (error) {
        if (!controller.signal.aborted) setPhotoState(error instanceof InteractionRequiredAuthError ? 'consent' : 'error')
      }
    }
    void loadPhoto()
    return () => controller.abort()
  }, [photoAttempt])

  const savePhoto = useCallback(async (file: File | null) => {
    if (file && (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type) || file.size === 0 || file.size > 2 * 1024 * 1024)) {
      throw new Error('Choose a PNG, JPEG, or WebP image up to 2 MB.')
    }
    setPhotoState('saving')
    try {
      const token = await getApiToken()
      if (!token) throw new Error('Photo sync is unavailable.')
      const response = await fetch('/api/profile/photo', {
        method: file ? 'PUT' : 'DELETE',
        headers: { Authorization: `Bearer ${token}`, ...(file ? { 'Content-Type': file.type } : {}) },
        body: file,
      })
      if (!response.ok) throw new Error('Unable to save your photo. Please try again.')
      setCustomPhoto(file)
      setPhotoState('ready')
    } catch (error) {
      setPhotoState(error instanceof InteractionRequiredAuthError ? 'consent' : 'ready')
      throw error instanceof InteractionRequiredAuthError ? new Error('Allow photo sync to continue.') : error
    }
  }, [])

  const retry = useCallback(() => setAttempt((value) => value + 1), [])
  const authorize = useCallback(async () => {
    try { await authorizeGraph() } catch { setState('error') }
  }, [])
  const retryPhoto = useCallback(() => setPhotoAttempt((value) => value + 1), [])
  const authorizePhoto = useCallback(async () => {
    try { await authorizeApi() } catch { setPhotoState('error') }
  }, [])
  const uploadPhoto = useCallback((file: File) => savePhoto(file), [savePhoto])
  const removePhoto = useCallback(() => savePhoto(null), [savePhoto])
  return <ProfileContext.Provider value={{ user, photoUrl: customPhotoUrl || graphPhotoUrl, state, retry, authorize, photoState, hasCustomPhoto: !!customPhoto, uploadPhoto, removePhoto, retryPhoto, authorizePhoto }}>{children}</ProfileContext.Provider>
}

export function useGraphProfile() {
  const context = useContext(ProfileContext)
  if (!context) throw new Error('Graph profile provider is missing.')
  return context
}
