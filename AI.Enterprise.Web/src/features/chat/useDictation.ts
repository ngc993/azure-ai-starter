import { useEffect, useRef, useState, type Dispatch, type SetStateAction } from 'react'

type DictationState = 'idle' | 'connecting' | 'recording' | 'finalizing'
type Session = {
  closed: boolean
  stopping: boolean
  chunks: number
  text: string
  partial: string
  socket?: WebSocket
  stream?: MediaStream
  audio?: AudioContext
  capture?: AudioWorkletNode
  timer?: ReturnType<typeof setTimeout>
}

function encode(buffer: ArrayBuffer) {
  let binary = ''
  for (const byte of new Uint8Array(buffer)) binary += String.fromCharCode(byte)
  return btoa(binary)
}

function releaseAudio(session: Session) {
  session.capture?.disconnect()
  session.stream?.getTracks().forEach((track) => track.stop())
  if (session.audio) void session.audio.close().catch(() => {})
  session.capture = undefined
  session.stream = undefined
  session.audio = undefined
}

function dispose(session: Session) {
  if (session.closed) return
  session.closed = true
  if (session.timer) clearTimeout(session.timer)
  releaseAudio(session)
  session.socket?.close()
}

export function useDictation(setMessage: Dispatch<SetStateAction<string>>, context: string) {
  const current = useRef<Session | null>(null)
  const [state, setState] = useState<DictationState>('idle')
  const [status, setStatus] = useState('')
  const [preview, setPreview] = useState('')

  useEffect(() => {
    setState('idle')
    setStatus('')
    setPreview('')
    return () => {
      if (current.current) dispose(current.current)
      current.current = null
    }
  }, [context])

  function finish(session: Session, text: string, message: string) {
    if (current.current !== session) return
    current.current = null
    dispose(session)
    const result = text.trim()
    if (result) setMessage((draft) => draft ? draft + (/[\s]$/.test(draft) ? '' : ' ') + result : result)
    setPreview('')
    setState('idle')
    setStatus(message)
  }

  function stop() {
    const session = current.current
    if (!session) return
    if (state === 'connecting') { finish(session, '', 'Dictation cancelled.'); return }
    if (state !== 'recording') return
    session.stopping = true
    releaseAudio(session)
    if (!session.chunks || session.socket?.readyState !== WebSocket.OPEN) {
      finish(session, '', 'No audio captured. Try again.')
      return
    }
    setState('finalizing')
    setStatus('Finishing transcription…')
    session.socket.send(JSON.stringify({ type: 'input_audio_buffer.commit' }))
    session.timer = setTimeout(() => finish(session, session.text + session.partial, 'Transcription timed out. Review the text before sending.'), 15000)
  }

  async function start() {
    if (current.current) return
    const session: Session = { closed: false, stopping: false, chunks: 0, text: '', partial: '' }
    current.current = session
    setState('connecting')
    setStatus('Connecting to transcription…')
    setPreview('')
    try {
      if (!navigator.mediaDevices?.getUserMedia || !window.AudioContext) throw new Error('Microphone access requires HTTPS or localhost.')
      const audio = new AudioContext({ sampleRate: 24000 })
      session.audio = audio
      await audio.resume()
      if (session.closed) return
      const stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true } })
      if (session.closed) { stream.getTracks().forEach((track) => track.stop()); return }
      session.stream = stream
      await audio.audioWorklet.addModule('/pcm-capture.js')
      if (session.closed) return
      const capture = new AudioWorkletNode(audio, 'pcm-capture')
      session.capture = capture
      const silent = audio.createGain()
      silent.gain.value = 0
      audio.createMediaStreamSource(stream).connect(capture).connect(silent).connect(audio.destination)
      const scheme = window.location.protocol === 'https:' ? 'wss:' : 'ws:'
      const socket = new WebSocket(`${scheme}//${window.location.host}/api/voice/transcription`)
      session.socket = socket
      session.timer = setTimeout(() => finish(session, '', 'Transcription connection timed out. Try again.'), 15000)
      capture.port.onmessage = (event: MessageEvent<ArrayBuffer>) => {
        if (session.closed || session.stopping || socket.readyState !== WebSocket.OPEN || stateRef.current !== 'recording') return
        if (socket.bufferedAmount > 1024 * 1024) { finish(session, session.text + session.partial, 'Connection too slow. Review the partial transcript.'); return }
        socket.send(JSON.stringify({ type: 'input_audio_buffer.append', audio: encode(event.data) }))
        session.chunks++
      }
      socket.onmessage = (event) => {
        if (session.closed) return
        try {
          const data = JSON.parse(String(event.data)) as { type: string; delta?: string; intermediate?: string; transcript?: string; error?: { message?: string } }
          if (data.type === 'session.created') {
            socket.send(JSON.stringify({ type: 'session.update', session: { type: 'transcription', audio: { input: { format: { type: 'audio/pcm', rate: 24000 }, transcription: { model: 'mai-transcribe-2-streaming' }, turn_detection: null } } } }))
          } else if (data.type === 'session.updated') {
            if (session.timer) clearTimeout(session.timer)
            session.timer = undefined
            stateRef.current = 'recording'
            setState('recording')
            setStatus('Listening… Select stop when finished.')
          } else if (data.type === 'conversation.item.input_audio_transcription.delta') {
            session.text += data.delta ?? ''
            session.partial = ''
            setPreview(session.text)
          } else if (data.type === 'conversation.item.input_audio_transcription.intermediate') {
            session.partial = data.intermediate ?? ''
            setPreview(session.text + session.partial)
          } else if (data.type === 'conversation.item.input_audio_transcription.completed') {
            const transcript = data.transcript ?? session.text + session.partial
            finish(session, transcript, transcript.trim() ? 'Transcript added. Review before sending.' : 'No speech recognized. Try again.')
          } else if (data.type === 'conversation.item.input_audio_transcription.failed' || data.type === 'error') {
            finish(session, session.text + session.partial, 'Transcription failed. Review any partial text before sending.')
          }
        } catch { finish(session, session.text + session.partial, 'Invalid transcription response. Review any partial text before sending.') }
      }
      socket.onerror = () => finish(session, session.text + session.partial, 'Transcription connection failed. Review any partial text before sending.')
      socket.onclose = () => finish(session, session.text + session.partial, 'Transcription connection closed. Review any partial text before sending.')
      stream.getAudioTracks().forEach((track) => { track.onended = () => finish(session, session.text + session.partial, 'Microphone disconnected. Review any partial text before sending.') })
    } catch (error) {
      const message = error instanceof Error ? error.message : 'Microphone unavailable.'
      finish(session, '', `Unable to start dictation: ${message}`)
    }
  }

  const stateRef = useRef<DictationState>('idle')
  useEffect(() => { stateRef.current = state }, [state])

  return { state, status, preview, start, stop }
}
