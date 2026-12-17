import './voice.css'
import { useEffect, useImperativeHandle, useRef, useState, type Ref } from 'react'
import type { Mode } from '../../shared/types'
import { Button } from '../../shared/ui/Button'
import { LoadingState } from '../../shared/ui/LoadingState'
import type { ConversationSummary } from '../../shared/useConversationHistory'
import { useGraphProfile } from '../profile/GraphProfile'
import { apiFetch } from '../../shared/apiFetch'
import { ArrowDown, AudioLines, FileText, Mic, MicOff, Save, Square, Trash2 } from 'lucide-react'

type Session = {
  stopped: boolean
  socket?: WebSocket
  transcriptionSocket?: WebSocket
  voiceReady: boolean
  transcriptionReady: boolean
  voiceTurns: string[]
  transcriptionTurns: string[]
  transcriptMap: Map<string, string>
  transcriptText: Map<string, string>
  transcriptPartial: Map<string, string>
  activeTranscriptionId?: string
  transcriptionNumber: number
  liveVoiceIds: Set<string>
  completedTranscripts: Set<string>
  stream?: MediaStream
  audio?: AudioContext
  capture?: AudioWorkletNode
  sources: Set<AudioBufferSourceNode>
  nextPlayback: number
  ready: boolean
  playingItem?: string
  playingResponse?: string
  playbackStart: number
  playbackDuration: number
  interruptedItems: Set<string>
  interruptedResponses: Set<string>
  responseId?: string
  muted: boolean

}

type ConversationEntry = { id: string; role: 'user' | 'assistant'; text: string }
type VoiceConversation = ConversationSummary
export type VoiceHandle = { openConversation: (id: string) => void; newConversation: () => void; canChangeMode: () => boolean; resetAfterHistoryDeletion: () => void }
export type VoiceState = { mode: Mode; id: string | null; busy: boolean }
type VoiceProps = {
  mode: Mode
  updateHistory: (updater: (items: VoiceConversation[]) => VoiceConversation[]) => void
  onStateChange: (state: VoiceState) => void
  ref: Ref<VoiceHandle>
}

function stopPlayback(session: Session) {
  for (const source of session.sources) source.stop()
  session.sources.clear()
  session.nextPlayback = 0
}

function dispose(session: Session) {
  if (session.stopped) return
  session.stopped = true
  session.ready = false
  session.capture?.disconnect()
  session.stream?.getTracks().forEach((track) => track.stop())
  stopPlayback(session)
  session.socket?.close()
  session.transcriptionSocket?.close()
  if (session.audio) void session.audio.close()
}

function encodeAudio(buffer: ArrayBuffer) {
  const bytes = new Uint8Array(buffer)
  let binary = ''
  for (const byte of bytes) binary += String.fromCharCode(byte)
  return btoa(binary)
}

function playAudio(session: Session, encoded: string, itemId: string) {
  const audio = session.audio
  if (!audio || session.stopped) return
  const bytes = atob(encoded)
  if (bytes.length % 2 !== 0) throw new Error('Invalid audio received.')
  const buffer = audio.createBuffer(1, bytes.length / 2, 24000)
  const samples = buffer.getChannelData(0)
  for (let i = 0; i < samples.length; i++) {
    const value = bytes.charCodeAt(i * 2) | (bytes.charCodeAt(i * 2 + 1) << 8)
    samples[i] = (value >= 32768 ? value - 65536 : value) / 32768
  }
  const source = audio.createBufferSource()
  source.buffer = buffer
  source.connect(audio.destination)
  source.onended = () => session.sources.delete(source)
  session.sources.add(source)
  const start = Math.max(audio.currentTime, session.nextPlayback)
  if (session.playingItem !== itemId) {
    session.playingItem = itemId
    session.playbackStart = start
    session.playbackDuration = 0
  }
  source.start(start)
  session.nextPlayback = start + buffer.duration
  session.playbackDuration += buffer.duration
}

export default function RealtimeVoice({ mode, updateHistory, onStateChange, ref }: VoiceProps) {
  const { photoUrl, user } = useGraphProfile()
  const current = useRef<Session | null>(null)
  const transcriptRef = useRef<HTMLDivElement>(null)
  const followTranscript = useRef(true)
  const [showLatest, setShowLatest] = useState(false)
  const [active, setActive] = useState(false)
  const [connected, setConnected] = useState(false)
  const [status, setStatus] = useState('Voice conversation is disconnected.')
  const [conversation, setConversation] = useState<ConversationEntry[]>([])
  const [muted, setMuted] = useState(false)
  const [level, setLevel] = useState(0)
  const [historyId, setHistoryId] = useState<string | null>(null)
  const [savedCount, setSavedCount] = useState(0)
  const [historyBusy, setHistoryBusy] = useState(false)
  const [historyStatus, setHistoryStatus] = useState('')

  async function openHistory(id: string) {
    setHistoryBusy(true)
    followTranscript.current = true
    setShowLatest(false)
    try {
      const response = await apiFetch(`/api/conversations/voice/${encodeURIComponent(id)}/messages?mode=${mode}`)
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const messages: ConversationEntry[] = await response.json()
      setConversation(messages)
      setSavedCount(messages.length)
      setHistoryId(id)
      setHistoryStatus('Conversation loaded.')
    } catch (error) { setHistoryStatus(`Unable to load conversation: ${String(error)}`) }
    finally { setHistoryBusy(false) }
  }

  function canLeaveHistory() {
    if (active || historyBusy) {
      setHistoryStatus('End the voice session and wait for any operation to finish first.')
      return false
    }
    return conversation.length <= savedCount || window.confirm('Discard the unsaved transcript?')
  }

  function selectHistory(id: string) {
    if (id === historyId || !canLeaveHistory()) return
    void openHistory(id)
  }

  function newHistory() {
    if (!canLeaveHistory()) return
    followTranscript.current = true; setShowLatest(false)
    setHistoryId(null); setConversation([]); setSavedCount(0); setHistoryStatus('')
  }

  useImperativeHandle(ref, () => ({ openConversation: selectHistory, newConversation: newHistory, canChangeMode: canLeaveHistory, resetAfterHistoryDeletion: () => {
    followTranscript.current = true
    setShowLatest(false)
    setHistoryId(null)
    setConversation([])
    setSavedCount(0)
    setHistoryStatus('')
  } }))

  useEffect(() => {
    onStateChange({ mode, id: historyId, busy: active || historyBusy })
  }, [mode, historyId, active, historyBusy, onStateChange])

  async function saveHistory() {
    if (historyBusy || active || savedCount >= conversation.length) return
    if (conversation.some((item) => item.text === 'Transcribing...')) {
      setHistoryStatus('Wait for transcription to finish before saving.')
      return
    }
    setHistoryBusy(true)
    let id = historyId
    let count = savedCount
    try {
      if (!id) {
        const title = `Voice conversation ${new Date().toLocaleString()}`
        const response = await apiFetch('/api/conversations/voice', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ title, mode }) })
        if (!response.ok) throw new Error(`HTTP ${response.status}`)
        const created: VoiceConversation = await response.json()
        id = created.id
        setHistoryId(id)
        updateHistory((items) => [created, ...items])
      }
      while (count < conversation.length) {
        const batch = conversation.slice(count, count + 20).map(({ role, text }) => ({ role, text }))
        const response = await apiFetch(`/api/conversations/voice/${encodeURIComponent(id)}/messages?mode=${mode}`, {
          method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(batch),
        })
        if (!response.ok) throw new Error(`HTTP ${response.status}`)
        count += batch.length
        setSavedCount(count)
      }
      setHistoryStatus('Conversation saved to Azure.')
    } catch (error) { setHistoryStatus(`Unable to save conversation: ${String(error)}. Reload before retrying to avoid duplicate messages.`) }
    finally { setHistoryBusy(false) }
  }

  async function deleteHistory() {
    if (!historyId || historyBusy || !window.confirm('Delete this voice conversation from Azure Foundry?')) return
    setHistoryBusy(true)
    try {
      const response = await apiFetch(`/api/conversations/voice/${encodeURIComponent(historyId)}?mode=${mode}`, { method: 'DELETE' })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      updateHistory((items) => items.filter((item) => item.id !== historyId))
      setHistoryId(null); setConversation([]); setSavedCount(0)
      setHistoryStatus('Conversation deleted.')
    } catch (error) { setHistoryStatus(`Unable to delete conversation: ${String(error)}`) }
    finally { setHistoryBusy(false) }
  }

  useEffect(() => () => {
    if (current.current) dispose(current.current)
    current.current = null
  }, [])

  useEffect(() => {
    const transcript = transcriptRef.current
    if (transcript && followTranscript.current) transcript.scrollTop = transcript.scrollHeight
  }, [conversation])

  function finish(session: Session, message: string) {
    if (current.current !== session) return
    const interruptedId = session.sources.size > 0 ? session.playingResponse : session.responseId
    setConversation((entries) => entries.map((entry) => {
      if (entry.id === interruptedId && entry.role === 'assistant') return { ...entry, text: '(Assistant response interrupted)' }
      if (session.liveVoiceIds.has(entry.id) && ![...session.transcriptMap].some(([id, voiceId]) => voiceId === entry.id && session.completedTranscripts.has(id)))
        return { ...entry, text: '(Transcription incomplete)' }
      return entry
    }))
    current.current = null
    dispose(session)
    setActive(false)
    setConnected(false)
    setMuted(false)
    setLevel(0)
    setStatus(message)
  }

  async function start() {
    if (current.current) return
    const session: Session = { stopped: false, sources: new Set(), nextPlayback: 0, ready: false, voiceReady: false, transcriptionReady: false, voiceTurns: [], transcriptionTurns: [], transcriptMap: new Map(), transcriptText: new Map(), transcriptPartial: new Map(), transcriptionNumber: 0, liveVoiceIds: new Set(), completedTranscripts: new Set(), playbackStart: 0, playbackDuration: 0, interruptedItems: new Set(), interruptedResponses: new Set(), muted: false }
    current.current = session
    setActive(true)
    setStatus('Connecting and requesting microphone access...')
    try {
      session.audio = new AudioContext({ sampleRate: 24000 })
      await session.audio.resume()
      if (session.stopped) return
      const stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true } })
      if (session.stopped) {
        stream.getTracks().forEach((track) => track.stop())
        return
      }
      session.stream = stream
      await session.audio.audioWorklet.addModule('/pcm-capture.js')
      if (session.stopped) return
      const capture = new AudioWorkletNode(session.audio, 'pcm-capture')
      session.capture = capture
      const silent = session.audio.createGain()
      silent.gain.value = 0
      session.audio.createMediaStreamSource(stream).connect(capture).connect(silent).connect(session.audio.destination)
      capture.port.onmessage = (event: MessageEvent<ArrayBuffer>) => {
        const socket = session.socket
        if (!session.ready || session.muted || !socket || socket.readyState !== WebSocket.OPEN) return
        const samples = new DataView(event.data)
        let energy = 0
        for (let i = 0; i < samples.byteLength; i += 2) {
          const sample = samples.getInt16(i, true) / 32768
          energy += sample * sample
        }
        setLevel(Math.min(1, Math.sqrt(energy / (samples.byteLength / 2)) * 6))
        const transcription = session.transcriptionSocket
        if (!transcription || transcription.readyState !== WebSocket.OPEN) return
        if (socket.bufferedAmount > 1024 * 1024 || transcription.bufferedAmount > 1024 * 1024) {
          finish(session, 'Connection is too slow. The voice conversation has stopped.')
          return
        }
        const audio = JSON.stringify({ type: 'input_audio_buffer.append', audio: encodeAudio(event.data) })
        socket.send(audio)
        transcription.send(audio)
      }
      const scheme = window.location.protocol === 'https:' ? 'wss:' : 'ws:'
      const transcription = new WebSocket(`${scheme}//${window.location.host}/api/voice/transcription`)
      session.transcriptionSocket = transcription
      function updateReady() {
        if (!session.voiceReady || !session.transcriptionReady || session.stopped) return
        session.ready = true
        setConnected(true)
        setStatus('Connected. Speak into your microphone.')
      }
      function syncTranscripts() {
        while (session.voiceTurns.length && session.transcriptionTurns.length) {
          const voiceId = session.voiceTurns.shift()!
          const transcriptionId = session.transcriptionTurns.shift()!
          session.transcriptMap.set(transcriptionId, voiceId)
        }
        for (const [transcriptionId, voiceId] of session.transcriptMap) {
          const text = session.transcriptText.get(transcriptionId) ?? ''
          const partial = session.transcriptPartial.get(transcriptionId) ?? ''
          setConversation((entries) => entries.map((entry) => entry.id === voiceId ? { ...entry, text: text + partial || 'Transcribing...' } : entry))
        }
      }
      transcription.onmessage = (event) => {
        if (session.stopped) return
        try {
          const message = JSON.parse(String(event.data)) as { type: string; item_id?: string; delta?: string; intermediate?: string; transcript?: string; error?: { message?: string } }
          if (message.type === 'session.created') {
            transcription.send(JSON.stringify({ type: 'session.update', session: { type: 'transcription', audio: { input: { format: { type: 'audio/pcm', rate: 24000 }, transcription: { model: 'mai-transcribe-2-streaming' }, turn_detection: null } } } }))
          } else if (message.type === 'session.updated') {
            session.transcriptionReady = true
            updateReady()
          } else if (message.type === 'error') {
            finish(session, `Transcription service error: ${message.error?.message ?? 'Unknown error'}`)
          } else if (message.type === 'input_audio_buffer.committed' || message.type.startsWith('conversation.item.input_audio_transcription.')) {
            const id = message.item_id ?? session.activeTranscriptionId ?? `transcription-${++session.transcriptionNumber}`
            session.activeTranscriptionId = id
            if (!session.transcriptMap.has(id) && !session.transcriptionTurns.includes(id)) session.transcriptionTurns.push(id)
            if (message.type === 'conversation.item.input_audio_transcription.delta') { session.transcriptText.set(id, (session.transcriptText.get(id) ?? '') + (message.delta ?? '')); session.transcriptPartial.delete(id) }
            if (message.type === 'conversation.item.input_audio_transcription.intermediate') session.transcriptPartial.set(id, message.intermediate ?? '')
            if (message.type === 'conversation.item.input_audio_transcription.completed') { session.transcriptText.set(id, message.transcript?.trim() || '(No speech recognized)'); session.transcriptPartial.delete(id); session.completedTranscripts.add(id); session.activeTranscriptionId = undefined }
            if (message.type === 'conversation.item.input_audio_transcription.failed') { session.transcriptText.set(id, '(Transcription unavailable)'); session.transcriptPartial.delete(id); session.completedTranscripts.add(id); session.activeTranscriptionId = undefined }
            syncTranscripts()
          }
        } catch { finish(session, 'Invalid transcription service message.') }
      }
      transcription.onerror = () => finish(session, 'Transcription connection failed. Check the MAI deployment and access.')
      transcription.onclose = () => finish(session, 'Transcription connection closed.')
      const socket = new WebSocket(`${scheme}//${window.location.host}/api/voice/realtime?mode=${mode}`)
      session.socket = socket
      socket.onmessage = (event) => {
        if (session.stopped) return
        try {
          const message = JSON.parse(String(event.data)) as { type: string; delta?: string; transcript?: string; item_id?: string; response_id?: string; response?: { id?: string; status?: string }; error?: { message?: string } }
          switch (message.type) {
            case 'session.created':
              socket.send(JSON.stringify({ type: 'session.update', session: { type: 'realtime', output_modalities: ['audio'], audio: { input: { format: { type: 'audio/pcm', rate: 24000 }, turn_detection: { type: 'server_vad', interrupt_response: true, create_response: true } }, output: { format: { type: 'audio/pcm', rate: 24000 } } } } }))
              break
            case 'session.updated':
              for (const entry of conversation.slice(0, savedCount)) {
                socket.send(JSON.stringify({ type: 'conversation.item.create', item: { type: 'message', role: entry.role,
                  content: [{ type: entry.role === 'user' ? 'input_text' : 'output_text', text: entry.text }] } }))
              }
              session.voiceReady = true
              updateReady()
              break
            case 'input_audio_buffer.speech_started':
              setStatus('Listening...')
              if (session.responseId || (session.sources.size > 0 && session.playingResponse)) {
                const interruptedId = session.responseId ?? session.playingResponse
                setConversation((entries) => entries.map((entry) => entry.id === interruptedId ? { ...entry, text: '(Assistant response interrupted)' } : entry))
              }
              if (message.item_id) {
                const id = message.item_id
                session.liveVoiceIds.add(id)
                setConversation((entries) => entries.some((entry) => entry.id === id) ? entries : [...entries, { id, role: 'user', text: 'Transcribing...' }])
                session.voiceTurns.push(id)
                syncTranscripts()
              }
              if (session.responseId) session.interruptedResponses.add(session.responseId)
              if (session.playingItem && session.audio && session.sources.size > 0) {
                const played = Math.max(0, Math.min(session.playbackDuration, session.audio.currentTime - session.playbackStart))
                socket.send(JSON.stringify({ type: 'conversation.item.truncate', item_id: session.playingItem, content_index: 0, audio_end_ms: Math.floor(played * 1000) }))
                session.interruptedItems.add(session.playingItem)
              }
              stopPlayback(session)
              session.playingItem = undefined
              break
            case 'input_audio_buffer.speech_stopped':
              setStatus('Thinking...')
              if (transcription.readyState === WebSocket.OPEN) transcription.send(JSON.stringify({ type: 'input_audio_buffer.commit' }))
              break
            case 'response.output_audio.delta':
              if (message.delta && message.item_id && !session.interruptedItems.has(message.item_id) && (!message.response_id || !session.interruptedResponses.has(message.response_id))) {
                setStatus('Speaking. You can interrupt at any time.')
                session.playingResponse = message.response_id
                playAudio(session, message.delta, message.item_id)
              }
              break
            case 'response.output_audio_transcript.delta':
              if (message.delta && message.response_id && !session.interruptedResponses.has(message.response_id)) {
                const id = message.response_id
                const delta = message.delta
                setConversation((entries) => {
                  const index = entries.findIndex((entry) => entry.id === id)
                  if (index < 0) return [...entries, { id, role: 'assistant', text: delta }]
                  return entries.map((entry, i) => i === index ? { ...entry, text: entry.text + delta } : entry)
                })
              }
              break
            case 'response.created':
              session.responseId = message.response?.id
              break
            case 'response.done':
              if (message.response?.id === session.responseId) session.responseId = undefined
              if (message.response?.status === 'failed') setStatus('The response failed. Try speaking again.')
              else if (message.response?.status !== 'cancelled') setStatus('Connected. Speak into your microphone.')
              break
            case 'error':
              if (!session.ready) finish(session, `Voice service error: ${message.error?.message ?? 'Unknown error'}`)
              else setStatus(`Voice service error: ${message.error?.message ?? 'Unknown error'}`)
              break
          }
        } catch {
          finish(session, 'Invalid message received from the voice service.')
        }
      }
      socket.onerror = () => finish(session, 'Voice connection failed.')
      socket.onclose = () => finish(session, 'Voice connection closed.')
      stream.getAudioTracks().forEach((track) => {
        track.onended = () => finish(session, 'Microphone disconnected.')
      })
    } catch (error) {
      finish(session, `Unable to start voice: ${String(error)}`)
    }
  }

  return (
    <section className="voice-panel" aria-label="Realtime voice conversation">
      {conversation.length === 0 && !active && <WorkspaceWelcome mode={mode} givenName={user?.givenName} />}
      <header className="voice-header">
        <div><p className="voice-eyebrow">VOICE SESSION</p><h2>Talk to your assistant</h2></div>
        <span className={`connection-badge ${connected ? 'is-connected' : ''}`}><span aria-hidden="true" />{connected ? 'Connected' : active ? 'Connecting' : 'Offline'}</span>
      </header>
      <div className="voice-stage">
        <div className={`voice-orb ${connected && !muted ? 'is-active' : ''}`} aria-hidden="true">
          <div className="voice-bars">{[0.45, 0.7, 1, 0.65, 0.85, 0.5, 0.75].map((weight, index) => <span key={index} style={{ height: `${8 + (muted ? 0 : level) * weight * 38}px` }} />)}</div>
        </div>
        <div className="voice-details">
        {active && !connected ? <LoadingState label={status} /> : <p className="voice-status" role="status">{muted ? 'Microphone muted' : status === 'Voice conversation is disconnected.' || status === 'Voice conversation stopped.' ? 'Ready to talk' : status}</p>}
        <p className="voice-hint">{!active && conversation.length > savedCount ? 'Save the transcript or start a new conversation before connecting.' : connected ? 'Speak naturally. You can interrupt at any time.' : active ? 'Setting up your voice session.' : 'Start a session and allow microphone access.'}</p>
        <div className="voice-controls">
          <Button variant={active ? 'danger' : 'primary'} disabled={!active && (historyBusy || conversation.length > savedCount)} onClick={() => active && current.current ? finish(current.current, 'Voice conversation stopped.') : void start()}>
            {active ? <Square size={15} aria-hidden="true" /> : <Mic size={16} aria-hidden="true" />}{active ? 'End conversation' : 'Start conversation'}
          </Button>
          {active && <Button variant="secondary" disabled={!connected} aria-pressed={muted} onClick={() => {
        const session = current.current
        if (!session) return
        session.muted = !session.muted
        setMuted(session.muted)
        if (session.muted) setLevel(0)
        if (session.muted && session.socket?.readyState === WebSocket.OPEN) session.socket.send(JSON.stringify({ type: 'input_audio_buffer.clear' }))
        if (session.muted && session.transcriptionSocket?.readyState === WebSocket.OPEN) session.transcriptionSocket.send(JSON.stringify({ type: 'input_audio_buffer.clear' }))
          }}>{muted ? <MicOff size={16} aria-hidden="true" /> : <Mic size={16} aria-hidden="true" />}{muted ? 'Unmute microphone' : 'Mute microphone'}</Button>}
        </div>
        </div>
      </div>
      <div className="conversation">
        <div className="conversation-heading"><div className="transcript-title"><span className="transcript-icon" aria-hidden="true"><FileText size={17} /></span><div><h3>Transcript</h3><p>{conversation.length === 0 ? 'Your conversation will appear here' : conversation.length > savedCount ? 'Unsaved changes' : 'Saved conversation'}</p></div></div>
          {conversation.length > 0 && <div className="transcript-actions">
            {conversation.length > savedCount && <Button variant="secondary" disabled={active || historyBusy} title={active ? 'End the conversation before saving' : 'Save transcript'} onClick={() => void saveHistory()}><Save size={15} aria-hidden="true" />Save</Button>}
            {historyId && <Button variant="ghost" size="icon" disabled={active || historyBusy} aria-label="Delete conversation" title={active ? 'End the conversation before deleting' : 'Delete conversation'} onClick={() => void deleteHistory()}><Trash2 size={16} aria-hidden="true" /></Button>}
          </div>}
        </div>
        {historyBusy ? <LoadingState className="voice-history-status" label="Updating conversation…" /> : <p className="voice-history-status" role="status">{historyStatus}</p>}
        <div className="conversation-list" ref={transcriptRef} aria-label="Conversation history" onScroll={(event) => {
          const element = event.currentTarget
          followTranscript.current = element.scrollHeight - element.scrollTop - element.clientHeight < 80
          setShowLatest(!followTranscript.current)
        }}>
          {conversation.length === 0 ? <div className="conversation-empty"><AudioLines size={22} aria-hidden="true" /><p>Start a conversation to see your transcript.</p></div> : conversation.map((entry) => (
            <div className={`conversation-entry ${entry.role}`} key={entry.id}>
              <span className="entry-avatar" aria-hidden="true">{entry.role === 'user' ? photoUrl ? <img src={photoUrl} alt="" /> : 'Y' : 'AI'}</span>
              <div><strong>{entry.role === 'user' ? user?.displayName || 'You' : 'Assistant'}</strong><p>{entry.text}</p></div>
            </div>
          ))}
        </div>
        {showLatest && <Button className="transcript-latest" onClick={() => { followTranscript.current = true; setShowLatest(false); if (transcriptRef.current) transcriptRef.current.scrollTop = transcriptRef.current.scrollHeight }}><ArrowDown size={15} aria-hidden="true" /> Latest messages</Button>}
        {conversation.length > 0 && <p className="conversation-note">{conversation.length > savedCount ? 'End the session and save to resume later. ' : ''}Transcriptions may contain errors; interrupted responses are marked.</p>}
      </div>
    </section>
  )
}

import { WorkspaceWelcome } from '../../shared/ui/WorkspaceWelcome'
