import { useEffect, useRef, useState } from 'react'

export function useMessageSpeech(context: string, unavailable: boolean) {
  const supported = typeof window !== 'undefined' && 'speechSynthesis' in window && 'SpeechSynthesisUtterance' in window
  const utteranceRef = useRef<SpeechSynthesisUtterance | null>(null)
  const [playingId, setPlayingId] = useState<string | null>(null)
  const [error, setError] = useState('')

  function stop() {
    if (!supported || !utteranceRef.current) return
    utteranceRef.current = null
    window.speechSynthesis.cancel()
    setPlayingId(null)
  }

  useEffect(() => {
    return () => {
      if (utteranceRef.current) {
        utteranceRef.current = null
        window.speechSynthesis.cancel()
      }
    }
  }, [context])

  useEffect(() => {
    if (unavailable && utteranceRef.current) {
      utteranceRef.current = null
      window.speechSynthesis.cancel()
      setPlayingId(null)
    }
  }, [unavailable])

  useEffect(() => { setPlayingId(null); setError('') }, [context])

  function toggle(id: string, text: string) {
    if (!supported || unavailable) return
    if (playingId === id) { stop(); return }
    stop()
    setError('')
    const utterance = new SpeechSynthesisUtterance(text)
    utteranceRef.current = utterance
    utterance.onend = () => {
      if (utteranceRef.current === utterance) { utteranceRef.current = null; setPlayingId(null) }
    }
    utterance.onerror = () => {
      if (utteranceRef.current === utterance) { utteranceRef.current = null; setPlayingId(null); setError('Unable to play this response on this device.') }
    }
    setPlayingId(id)
    window.speechSynthesis.speak(utterance)
  }

  return { supported, playingId, error, toggle }
}
