import { useEffect, useRef, useState } from 'react'

type Session = {
  stopped: boolean
  socket?: WebSocket
  stream?: MediaStream
  audio?: AudioContext
  capture?: AudioWorkletNode
  sources: Set<AudioBufferSourceNode>
  nextPlayback: number
  ready: boolean
  playingItem?: string
  playbackStart: number
  playbackDuration: number
  interruptedItems: Set<string>
  interruptedResponses: Set<string>
  responseId?: string
  muted: boolean
}

type ConversationEntry = { id: string; role: 'user' | 'assistant'; text: string }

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

export default function RealtimeVoice({ mode }: { mode: 'work' | 'personal' }) {
  const current = useRef<Session | null>(null)
  const entryNumber = useRef(0)
  const conversationEnd = useRef<HTMLDivElement>(null)
  const [active, setActive] = useState(false)
  const [connected, setConnected] = useState(false)
  const [status, setStatus] = useState('Voice conversation is disconnected.')
  const [conversation, setConversation] = useState<ConversationEntry[]>([])
  const [muted, setMuted] = useState(false)
  const [level, setLevel] = useState(0)

  useEffect(() => () => {
    if (current.current) dispose(current.current)
    current.current = null
  }, [])

  useEffect(() => {
    conversationEnd.current?.scrollIntoView({ block: 'nearest' })
  }, [conversation])

  function finish(session: Session, message: string) {
    if (current.current !== session) return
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
    const session: Session = { stopped: false, sources: new Set(), nextPlayback: 0, ready: false, playbackStart: 0, playbackDuration: 0, interruptedItems: new Set(), interruptedResponses: new Set(), muted: false }
    current.current = session
    setActive(true)
    setConversation([])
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
        if (socket.bufferedAmount > 1024 * 1024) {
          finish(session, 'Connection is too slow. The voice conversation has stopped.')
          return
        }
        socket.send(JSON.stringify({ type: 'input_audio_buffer.append', audio: encodeAudio(event.data) }))
      }
      const scheme = window.location.protocol === 'https:' ? 'wss:' : 'ws:'
      const socket = new WebSocket(`${scheme}//${window.location.host}/api/voice/realtime?mode=${mode}`)
      session.socket = socket
      socket.onmessage = (event) => {
        if (session.stopped) return
        try {
          const message = JSON.parse(String(event.data)) as { type: string; delta?: string; item_id?: string; response_id?: string; response?: { id?: string; status?: string }; error?: { message?: string } }
          switch (message.type) {
            case 'session.created':
              socket.send(JSON.stringify({ type: 'session.update', session: { type: 'realtime', output_modalities: ['audio'], audio: { input: { format: { type: 'audio/pcm', rate: 24000 }, turn_detection: { type: 'server_vad', interrupt_response: true, create_response: true } }, output: { format: { type: 'audio/pcm', rate: 24000 } } } } }))
              break
            case 'session.updated':
              session.ready = true
              setConnected(true)
              setStatus('Connected. Speak into your microphone.')
              break
            case 'input_audio_buffer.speech_started':
              setStatus('Listening...')
              {
                const id = `user-${++entryNumber.current}`
                setConversation((entries) => [...entries, { id, role: 'user', text: 'Voice message' }])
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
              break
            case 'response.output_audio.delta':
              if (message.delta && message.item_id && !session.interruptedItems.has(message.item_id) && (!message.response_id || !session.interruptedResponses.has(message.response_id))) {
                setStatus('Speaking. You can interrupt at any time.')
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
      <header className="voice-header">
        <div><p className="eyebrow">VOICE ASSISTANT</p><h2>Let’s talk.</h2><p className="voice-intro">A natural conversation, in real time.</p></div>
        <span className={`connection-badge ${connected ? 'is-connected' : ''}`}><span aria-hidden="true" />{connected ? 'Connected' : active ? 'Connecting' : 'Offline'}</span>
      </header>
      <div className="voice-stage">
        <div className={`voice-orb ${connected && !muted ? 'is-active' : ''}`} aria-hidden="true">
          <div className="voice-bars">{[0.45, 0.7, 1, 0.65, 0.85, 0.5, 0.75].map((weight, index) => <span key={index} style={{ height: `${8 + (muted ? 0 : level) * weight * 38}px` }} />)}</div>
        </div>
        <span className="level-label">MICROPHONE ACTIVITY</span>
        <p className="voice-status" role="status">{muted ? 'Microphone muted.' : status}</p>
        <p className="voice-hint">{connected ? 'Speak naturally. You can interrupt at any time.' : 'Connect and allow microphone access to start.'}</p>
        {mode === 'personal' && <p className="voice-suggestion">Try saying: “Use the daily wellbeing tip tool to give me today’s tip.”</p>}
        <div className="voice-controls">
          <button className={active ? 'voice-end' : 'voice-connect'} type="button" onClick={() => active && current.current ? finish(current.current, 'Voice conversation stopped.') : void start()}>
            {active ? 'End conversation' : 'Start conversation'}
          </button>
          {active && <button className="voice-mute" type="button" disabled={!connected} aria-pressed={muted} onClick={() => {
        const session = current.current
        if (!session) return
        session.muted = !session.muted
        setMuted(session.muted)
        if (session.muted) setLevel(0)
        if (session.muted && session.socket?.readyState === WebSocket.OPEN) session.socket.send(JSON.stringify({ type: 'input_audio_buffer.clear' }))
          }}>{muted ? 'Unmute' : 'Mute mic'}</button>}
        </div>
      </div>
      <div className="conversation">
        <div className="conversation-heading"><div><p className="eyebrow">LIVE SESSION</p><h3>Conversation</h3></div><span>Current session</span></div>
        <div className="conversation-list" aria-label="Conversation history">
          {conversation.length === 0 ? <p className="conversation-empty">Your conversation will appear here once you start talking.</p> : conversation.map((entry) => (
            <div className={`conversation-entry ${entry.role}`} key={entry.id}>
              <span className="entry-avatar" aria-hidden="true">{entry.role === 'user' ? 'Y' : 'AI'}</span>
              <div><strong>{entry.role === 'user' ? 'You' : 'Assistant'}</strong><p>{entry.text}</p></div>
            </div>
          ))}
          <div ref={conversationEnd} />
        </div>
        <p className="conversation-note">Assistant captions are shown as they arrive. Your voice messages are not transcribed here.</p>
      </div>
    </section>
  )
}
