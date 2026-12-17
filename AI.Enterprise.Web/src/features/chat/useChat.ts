import { useEffect, useState } from 'react'
import type { Mode } from '../../shared/types'
import type { AttachmentInfo, AvailableAgent, ChatMessage, Conversation, DraftAttachment, MessageMetadata } from './types'
import { useConversationHistory } from '../../shared/useConversationHistory'
import { useUserPreferences } from '../settings/UserPreferencesProvider'
import { apiFetch } from '../../shared/apiFetch'
import { chatSettingsEvent } from '../../shared/chatSettings'

async function ensureSuccess(response: Response) {
  if (response.ok) return
  if (response.status === 429) {
    const retryAfter = response.headers.get('Retry-After')
    throw new Error(`Azure Foundry is rate limited.${retryAfter ? ` Try again in ${retryAfter} seconds.` : ' Try again later.'} If this continues, check the deployment quota.`)
  }
  if (response.status === 400) {
    const detail: unknown = await response.json().catch(() => null)
    if (typeof detail === 'string') throw new Error(detail)
  }
  throw new Error(`HTTP ${response.status}`)
}

type StreamResult = { message: string; messageId: string | null; metadata: MessageMetadata }
type StreamEvent = { type: 'delta' | 'tool' | 'status' | 'accepted' | 'done' | 'error'; text?: string; message?: string; result?: StreamResult }

async function readStream(response: Response, onEvent: (event: StreamEvent) => void): Promise<StreamResult> {
  await ensureSuccess(response)
  if (!response.body) throw new Error('Streaming is unavailable in this browser.')
  const reader = response.body.getReader()
  const decoder = new TextDecoder()
  let buffer = ''
  const result: { current?: StreamResult } = {}
  function consume(line: string) {
    if (!line.trim()) return
    const event = JSON.parse(line) as StreamEvent
    if (event.type === 'error') throw new Error(event.message || 'The response was interrupted.')
    if (event.type === 'done') result.current = event.result
    else onEvent(event)
  }
  try {
    while (true) {
      const chunk = await reader.read()
      buffer += decoder.decode(chunk.value, { stream: !chunk.done })
      let newline = buffer.indexOf('\n')
      while (newline >= 0) {
        consume(buffer.slice(0, newline))
        buffer = buffer.slice(newline + 1)
        const completed = result.current
        if (completed) {
          if (typeof completed.message !== 'string') throw new Error('Invalid response received.')
          await reader.cancel().catch(() => {})
          return completed
        }
        newline = buffer.indexOf('\n')
      }
      if (chunk.done) break
    }
    if (buffer.trim()) consume(buffer)
    if (!result.current || typeof result.current.message !== 'string') throw new Error('The response ended before completion.')
    return result.current
  } catch (error) {
    await reader.cancel().catch(() => {})
    throw error
  } finally {
    reader.releaseLock()
  }
}

export function useChat() {
  const { preferences } = useUserPreferences()
  const [message, setMessage] = useState('')
  const [maxMessageLength, setMaxMessageLength] = useState<number | null>(null)
  const [messageLimitError, setMessageLimitError] = useState(false)
  const [messageLimitAttempt, setMessageLimitAttempt] = useState(0)
  const [selectedAgent, setSelectedAgent] = useState<AvailableAgent | null>(null)
  const [mode, setMode] = useState<Mode>(() => preferences.defaultMode)
  const { conversations, update: updateConversations, refresh: refreshHistory, error: historyError, loading: historyLoading } = useConversationHistory('text', mode)
  const [conversationId, setConversationId] = useState<string | null>(null)
  const [messages, setMessages] = useState<ChatMessage[]>([])
  const [chatStatus, setChatStatus] = useState('')
  const [pending, setPending] = useState(false)
  const [sendingText, setSendingText] = useState('')
  const [streamingText, setStreamingText] = useState('')
  const [incompleteText, setIncompleteText] = useState('')
  const [attachments, setAttachments] = useState<DraftAttachment[]>([])
  const [attachmentStatus, setAttachmentStatus] = useState('')
  const [sendingAttachments, setSendingAttachments] = useState<AttachmentInfo[]>([])

  useEffect(() => {
    const controller = new AbortController()
    setMessageLimitError(false)
    apiFetch('/api/text/config', { signal: controller.signal }).then(async (response) => {
      await ensureSuccess(response)
      const data: { maxMessageLength?: unknown } = await response.json()
      if (typeof data.maxMessageLength !== 'number' || !Number.isInteger(data.maxMessageLength) || data.maxMessageLength < 64 || data.maxMessageLength > 100000)
        throw new Error('Invalid message limit')
      if (!controller.signal.aborted) setMaxMessageLength(data.maxMessageLength)
    }).catch(() => { if (!controller.signal.aborted) { setMaxMessageLength(null); setMessageLimitError(true) } })
    return () => controller.abort()
  }, [messageLimitAttempt])

  useEffect(() => {
    const refresh = () => setMessageLimitAttempt((attempt) => attempt + 1)
    const onVisibilityChange = () => { if (!document.hidden) refresh() }
    const onStorage = (event: StorageEvent) => { if (event.key === chatSettingsEvent) refresh() }
    window.addEventListener(chatSettingsEvent, refresh)
    window.addEventListener('focus', refresh)
    window.addEventListener('storage', onStorage)
    document.addEventListener('visibilitychange', onVisibilityChange)
    return () => {
      window.removeEventListener(chatSettingsEvent, refresh)
      window.removeEventListener('focus', refresh)
      window.removeEventListener('storage', onStorage)
      document.removeEventListener('visibilitychange', onVisibilityChange)
    }
  }, [])

  function addAttachments(files: FileList | File[]) {
    const next = Array.from(files)
    if (attachments.length + next.length > 3) { setAttachmentStatus('You can attach up to three files.'); return }
    const allowed = /\.(pdf|png|jpe?g|webp|txt|md|csv|json|log)$/i
    const invalid = next.find((file) => !allowed.test(file.name) || !file.size || file.size > 5 * 1024 * 1024 || (/\.(txt|md|csv|json|log)$/i.test(file.name) && file.size > 1024 * 1024))
    if (invalid) { setAttachmentStatus('Use PDF, PNG, JPEG, WebP or UTF-8 text files, up to 5 MB each (1 MB for text).'); return }
    setAttachments((current) => [...current, ...next.map((file) => ({ key: crypto.randomUUID(), file }))])
    setAttachmentStatus('')
  }

  async function removeAttachment(key: string) {
    const item = attachments.find((value) => value.key === key)
    if (!item || pending) return
    if (item.uploaded && conversationId) {
      try {
        const response = await apiFetch(`/api/conversations/${encodeURIComponent(conversationId)}/attachments/${item.uploaded.id}?mode=${mode}`, { method: 'DELETE' })
        if (!response.ok && response.status !== 404 && response.status !== 409) throw new Error('Unable to remove uploaded file.')
      } catch { setAttachmentStatus('Unable to remove the uploaded file. Try again.'); return }
    }
    setAttachments((current) => current.filter((value) => value.key !== key))
    setAttachmentStatus('')
  }

  function discardAttachments() {
    if (attachments.length && !window.confirm('Discard the attachments in this draft?')) return false
    if (conversationId) for (const item of attachments) if (item.uploaded) {
      void apiFetch(`/api/conversations/${encodeURIComponent(conversationId)}/attachments/${item.uploaded.id}?mode=${mode}`, { method: 'DELETE' }).catch(() => {})
    }
    setAttachments([])
    setAttachmentStatus('')
    return true
  }

  async function loadMessages(id: string) {
    const response = await apiFetch(`/api/conversations/${encodeURIComponent(id)}/messages?mode=${mode}`)
    await ensureSuccess(response)
    const items = await response.json() as ChatMessage[]
    setMessages(items)
    return items
  }

  function changeMode(next: Mode) {
    if (pending || mode === next || !discardAttachments()) return
    setMode(next)
    setConversationId(null)
    setMessages([])
    setMessage('')
    setSelectedAgent(null)
    setChatStatus('')
    setIncompleteText('')
  }

  async function openConversation(id: string) {
    if (pending || !discardAttachments()) return
    setPending(true)
    setChatStatus('Loading conversation...')
    try {
      await loadMessages(id)
      setConversationId(id)
      setSelectedAgent(null)
      setIncompleteText('')
      setChatStatus('')
    } catch (error) {
      setChatStatus(`Error loading conversation: ${String(error)}`)
    } finally {
      setPending(false)
    }
  }

  async function deleteConversation() {
    if (!conversationId || pending) return
    const id = conversationId
    const title = conversations.find((item) => item.id === id)?.title ?? 'this conversation'
    if (!window.confirm(`Delete "${title}"? This removes the conversation from Azure Foundry.`)) return
    setPending(true)
    setChatStatus('Deleting conversation...')
    try {
      const response = await apiFetch(`/api/conversations/${encodeURIComponent(id)}?mode=${mode}`, { method: 'DELETE' })
      await ensureSuccess(response)
      updateConversations((current) => current.filter((item) => item.id !== id))
      setConversationId(null)
      setSelectedAgent(null)
      setAttachments([])
      setAttachmentStatus('')
      setMessages([])
      setIncompleteText('')
      setChatStatus('Conversation deleted.')
    } catch (error) {
      setChatStatus(`Error deleting conversation: ${String(error)}`)
    } finally {
      setPending(false)
    }
  }

  function newConversation() {
    if (pending || !discardAttachments()) return
    setConversationId(null)
    setMessages([])
    setMessage('')
    setSelectedAgent(null)
    setChatStatus('')
    setIncompleteText('')
  }

  function resetAfterHistoryDeletion() {
    setConversationId(null)
    setMessages([])
    setSelectedAgent(null)
    setAttachments([])
    setAttachmentStatus('')
    setChatStatus('')
    setIncompleteText('')
    refreshHistory()
  }

  async function sendMessage() {
    const text = message.trim() || (attachments.length ? 'Please review the attached files.' : '')
    if (!text || pending || maxMessageLength === null || message.length > maxMessageLength || text.length > maxMessageLength) return
    setPending(true)
    setChatStatus('Sending...')
    setSendingText(text)
    setSendingAttachments(attachments.flatMap((item) => item.uploaded ? [item.uploaded] : []))
    setStreamingText('')
    setIncompleteText('')
    let id = conversationId
    let partial = ''
    let completed: StreamResult | undefined
    let accepted = false
    let uploadedFiles = attachments.slice()
    const previousIds = new Set(messages.map((item) => item.id))
    try {
      if (!id) {
        const created = await apiFetch('/api/conversations', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ title: text, mode }),
        })
        await ensureSuccess(created)
        const conversation: Conversation = await created.json()
        id = conversation.id
        setConversationId(id)
        updateConversations((current) => [conversation, ...current])
      }
      for (const item of uploadedFiles) {
        if (item.uploaded) continue
        setChatStatus(`Uploading ${item.file.name}...`)
        const form = new FormData()
        form.append('file', item.file)
        const uploaded = await apiFetch(`/api/conversations/${encodeURIComponent(id)}/attachments?mode=${mode}`, { method: 'POST', body: form })
        if (!uploaded.ok) {
          const detail = await uploaded.text()
          let reason = detail
          try { const parsed: unknown = JSON.parse(detail); if (typeof parsed === 'string') reason = parsed } catch { /* Use the response text. */ }
          throw new Error(reason || `Upload failed (HTTP ${uploaded.status}).`)
        }
        const info = await uploaded.json() as AttachmentInfo
        uploadedFiles = uploadedFiles.map((value) => value.key === item.key ? { ...value, uploaded: info } : value)
        setAttachments(uploadedFiles)
        setSendingAttachments(uploadedFiles.flatMap((value) => value.uploaded ? [value.uploaded] : []))
      }
      const response = await apiFetch('/api/text/stream', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ message: text, conversationId: id, mode, agentId: selectedAgent?.id ?? null, attachmentIds: uploadedFiles.map((item) => item.uploaded!.id) }),
      })
      if (response.status === 400) setMessageLimitAttempt((attempt) => attempt + 1)
      completed = await readStream(response, (event) => {
        if (event.type === 'delta' && typeof event.text === 'string') {
          partial += event.text
          setStreamingText(partial)
          setChatStatus('')
        } else if (event.type === 'tool') {
          partial = ''
          setStreamingText('')
          setChatStatus(event.message || 'Using a tool...')
        } else if (event.type === 'accepted') {
          accepted = true
          setMessage('')
          setAttachments([])
          setAttachmentStatus('')
        } else if (event.type === 'status') setChatStatus(event.message || 'Preparing response...')
      })
      setMessage('')
      setAttachments([])
      const history = await apiFetch(`/api/conversations/${encodeURIComponent(id)}/messages?mode=${mode}`)
      await ensureSuccess(history)
      const items = await history.json() as ChatMessage[]
      const result = completed
      const synced = items.map((item) => item.id === result.messageId && !item.metadata ? { ...item, metadata: result.metadata } : item)
      const hasReply = synced.some((item) => item.role === 'assistant' && !previousIds.has(item.id) &&
        (result.messageId ? item.id === result.messageId : item.text === result.message))
      if (!hasReply) {
        if (!synced.some((item) => item.role === 'user' && !previousIds.has(item.id) && item.text === text))
          synced.push({ id: `temporary-user-${Date.now()}`, role: 'user', text, attachments: uploadedFiles.flatMap((item) => item.uploaded ? [item.uploaded] : []) })
        synced.push({ id: result.messageId || `temporary-assistant-${Date.now()}`, role: 'assistant', text: result.message, metadata: result.metadata })
      }
      setMessages(synced)
      setChatStatus(hasReply ? '' : 'Response received. Reopen this conversation to refresh its history.')
    } catch (error) {
      if (completed) {
        const result = completed
        setMessages((items) => [...items, { id: `temporary-user-${Date.now()}`, role: 'user', text, attachments: uploadedFiles.flatMap((item) => item.uploaded ? [item.uploaded] : []) }, { id: result.messageId || `temporary-assistant-${Date.now()}`, role: 'assistant', text: result.message, metadata: result.metadata }])
        setChatStatus('Response received, but history could not be refreshed. Reopen this conversation to sync it.')
      } else {
        let persisted = false
        if (id) {
          try {
            const items = await loadMessages(id)
            persisted = !!partial && items.some((item) => !previousIds.has(item.id) && item.role === 'assistant' && item.text.startsWith(partial))
          } catch { /* Keep the last visible messages. */ }
        }
        if (partial && !persisted) setIncompleteText(partial)
        if (accepted) setMessage('')
        const detail = (error instanceof Error ? error.message : String(error)).trim() || 'The response was interrupted.'
        const sentence = /[.!?]$/.test(detail) ? detail : `${detail}.`
        const retryAdvice = detail.toLowerCase().includes('check the conversation before retrying')
          ? '' : ' Check the conversation before retrying.'
        setChatStatus(`Error sending message: ${sentence}${retryAdvice}`)
      }
    } finally {
      setStreamingText('')
      setSendingText('')
      setSendingAttachments([])
      setPending(false)
    }
  }


  return { message, setMessage, maxMessageLength, messageLimitError, retryMessageLimit: () => setMessageLimitAttempt((attempt) => attempt + 1), selectedAgent, setSelectedAgent, mode, conversations, conversationId, messages, chatStatus, historyError, historyLoading, pending, sendingText, sendingAttachments, streamingText, incompleteText, attachments, attachmentStatus, addAttachments, removeAttachment, changeMode, openConversation, deleteConversation, sendMessage, newConversation, resetAfterHistoryDeletion, refreshHistory }
}
