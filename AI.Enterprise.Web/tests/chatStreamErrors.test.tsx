// @vitest-environment jsdom
import { act, useEffect } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { useChat } from '../src/features/chat/useChat'
import { apiFetch } from '../src/shared/apiFetch'

vi.mock('../src/shared/apiFetch', () => ({ apiFetch: vi.fn() }))
vi.mock('../src/features/settings/UserPreferencesProvider', () => ({
  useUserPreferences: () => ({ preferences: { defaultMode: 'work' } }),
}))
vi.mock('../src/shared/useConversationHistory', () => ({
  useConversationHistory: () => ({ conversations: [], update: vi.fn(), refresh: vi.fn(), error: '', loading: false }),
}))

let root: Root
let chat: ReturnType<typeof useChat>
let serverError: string
let streamedRequests: Record<string, unknown>[]
const attachment = { id: '11111111-1111-4111-8111-111111111111', name: 'example.txt', contentType: 'text/plain', size: 7 }
const json = (body: unknown) => new Response(JSON.stringify(body), { headers: { 'Content-Type': 'application/json' } })
function Harness() {
  const current = useChat()
  useEffect(() => { chat = current }, [current])
  return <p>{current.chatStatus}</p>
}

beforeEach(() => {
  vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true)
  vi.clearAllMocks()
  streamedRequests = []
  vi.mocked(apiFetch).mockImplementation(async (url, init) => {
    if (url === '/api/text/config') return json({ maxMessageLength: 4000 })
    if (url === '/api/conversations') return json({ id: 'conversation', title: 'Question', createdAt: 1 })
    if (url.endsWith('/attachments?mode=work')) return json(attachment)
    if (url === '/api/text/stream') {
      streamedRequests.push(JSON.parse(String(init?.body)) as Record<string, unknown>)
      return new Response(new TextEncoder().encode(
        JSON.stringify({ type: 'accepted', messageId: 'user-message' }) + '\n' +
        JSON.stringify({ type: 'error', message: serverError }) + '\n'
      ), { headers: { 'Content-Type': 'application/x-ndjson' } })
    }
    if (url.endsWith('/messages?mode=work'))
      return json([{ id: 'user-message', role: 'user', text: 'Question', attachments: [attachment] }])
    throw new Error(`Unexpected fixture endpoint: ${url}`)
  })
  const container = document.createElement('div')
  document.body.append(container)
  root = createRoot(container)
})

afterEach(async () => {
  await act(async () => root.unmount())
  document.body.replaceChildren()
  vi.unstubAllGlobals()
})

it.each([
  ['The response was interrupted. Check the conversation before retrying.',
    'Error sending message: The response was interrupted. Check the conversation before retrying.'],
  ['The response was interrupted',
    'Error sending message: The response was interrupted. Check the conversation before retrying.'],
  ['The response was interrupted. check the conversation before retrying',
    'Error sending message: The response was interrupted. check the conversation before retrying.'],
])('shows server interruption guidance once and retains the accepted attachment message: %s', async (message, expected) => {
  serverError = message
  await act(async () => root.render(<Harness />))
  expect(chat.maxMessageLength).toBe(4000)
  await act(async () => {
    chat.setMessage('Question')
    chat.addAttachments([new File(['example'], 'example.txt', { type: 'text/plain' })])
  })
  await act(async () => chat.sendMessage())
  expect(chat.chatStatus).toBe(expected)
  expect(chat.chatStatus.toLowerCase().match(/check the conversation before retrying/g)).toHaveLength(1)
  expect(chat.chatStatus).not.toContain('Error: Error:')
  expect(chat.chatStatus).not.toContain('..')
  expect(streamedRequests).toHaveLength(1)
  expect(streamedRequests[0].attachmentIds).toEqual([attachment.id])
  expect(chat.messages).toHaveLength(1)
  expect(chat.messages[0].attachments).toEqual([attachment])
  expect(chat.message).toBe('')
  expect(chat.attachments).toEqual([])
  expect(chat.pending).toBe(false)
})
