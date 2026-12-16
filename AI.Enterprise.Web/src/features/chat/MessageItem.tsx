import { AudioLines, Check, ChevronDown, Copy, FileText, Square, UserRound } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'
import rehypeHighlight from 'rehype-highlight'
import { Button } from '../../shared/ui/Button'
import { AgentIcon } from '../../shared/ui/AgentIcon'
import type { ChatMessage } from './types'
import type { Mode } from '../../shared/types'
import { apiFetch } from '../../shared/apiFetch'

type Props = {
  message: ChatMessage
  userPhotoUrl?: string | null
  userName?: string | null
  speechSupported: boolean
  speechUnavailable: boolean
  playing: boolean
  streaming?: boolean
  onSpeak: (text: string) => void
  conversationId?: string | null
  mode?: Mode
}

export function MessageItem({ message, userPhotoUrl, userName, speechSupported, speechUnavailable, playing, streaming = false, onSpeak, conversationId, mode }: Props) {
  const assistant = message.role === 'assistant'
  const contentRef = useRef<HTMLDivElement>(null)
  const [copyStatus, setCopyStatus] = useState<'idle' | 'copied' | 'error'>('idle')
  const [downloadError, setDownloadError] = useState('')

  useEffect(() => {
    if (copyStatus !== 'copied') return
    const timer = window.setTimeout(() => setCopyStatus('idle'), 2500)
    return () => window.clearTimeout(timer)
  }, [copyStatus])

  async function copyResponse() {
    try {
      if (!navigator.clipboard?.writeText) throw new Error('Clipboard unavailable')
      await navigator.clipboard.writeText(message.text)
      setCopyStatus('copied')
    } catch {
      setCopyStatus('error')
    }
  }
  async function downloadAttachment(url: string, name: string) {
    setDownloadError('')
    try {
      const response = await apiFetch(url)
      if (!response.ok) throw new Error('Download unavailable')
      const objectUrl = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = objectUrl
      link.download = name
      link.click()
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000)
    } catch { setDownloadError('Unable to download the attachment. Please try again.') }
  }
  return (
    <article className={`chat-message ${assistant ? 'chat-message--assistant' : 'chat-message--user'}`}>
      <span className="message-avatar" aria-hidden="true">{assistant ? <AgentIcon name={message.metadata?.agentIcon} size={17} /> : userPhotoUrl ? <img src={userPhotoUrl} alt="" /> : <UserRound size={17} />}</span>
      <div className="message-content">
        <div className="message-heading"><strong>{assistant ? message.metadata?.agentName || 'AI Enterprise' : userName || 'You'}</strong>{assistant && <span>{streaming ? 'Writing…' : 'Assistant'}</span>}</div>
        <div className={`message-text${assistant ? ' markdown-content' : ''}`} ref={contentRef}>
          {assistant ? <Markdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeHighlight]} skipHtml disallowedElements={['img']} components={{
            a: ({ href, children }) => <a href={href} target="_blank" rel="noopener noreferrer">{children}</a>,
            table: ({ children }) => <div className="markdown-table"><table>{children}</table></div>,
          }}>{message.text}</Markdown> : message.text}
        </div>
        {message.attachments && message.attachments.length > 0 && conversationId && mode && <ul className="message-attachments" aria-label="Message attachments">{message.attachments.map((file) => <li key={file.id}><button type="button" onClick={() => void downloadAttachment(`/api/conversations/${encodeURIComponent(conversationId)}/attachments/${encodeURIComponent(file.id)}?mode=${mode}`, file.name)}><FileText size={15} aria-hidden="true" /><span>{file.name}</span><small>{(file.size / 1024).toFixed(0)} KB</small></button></li>)}</ul>}
        {downloadError && <p className="copy-status" role="alert">{downloadError}</p>}
        {assistant && !streaming && <div className="message-actions">
          <Button variant="ghost" size="icon" disabled={!speechSupported || speechUnavailable} aria-label={playing ? 'Stop reading response' : 'Read response aloud'} title={!speechSupported ? 'Speech playback is not available in this browser' : speechUnavailable ? 'End voice or dictation before playback' : playing ? 'Stop reading' : 'Read aloud'} onClick={() => onSpeak(contentRef.current?.innerText || message.text)}>{playing ? <Square size={15} aria-hidden="true" /> : <AudioLines size={17} aria-hidden="true" />}</Button>
          <Button variant="ghost" size="icon" aria-label="Copy response" title="Copy response as Markdown" onClick={() => void copyResponse()}>{copyStatus === 'copied' ? <Check size={17} aria-hidden="true" /> : <Copy size={17} aria-hidden="true" />}</Button>
          <details className="message-details">
            <summary>Response details <ChevronDown size={14} aria-hidden="true" /></summary>
            {message.metadata ? <div className="message-metadata">
              <div><span>Agent</span><strong>{message.metadata.agentName}</strong></div>
              <div><span>Deployment</span><strong>{message.metadata.deploymentName || 'Not used'}</strong></div>
              <div><span>Tools called</span>{message.metadata.tools.length ? <ul>{message.metadata.tools.map((tool, index) => <li key={index}>{tool.name} <span>· {tool.succeeded ? 'Completed' : 'Failed'}</span></li>)}</ul> : <strong>None</strong>}</div>
            </div> : <p className="message-metadata-empty">Details are unavailable for this response.</p>}
          </details>
        </div>}
        {assistant && !streaming && <p className="copy-status" role="status">{copyStatus === 'copied' ? 'Response copied.' : copyStatus === 'error' ? 'Unable to copy. Select the response and copy it manually.' : ''}</p>}
      </div>
    </article>
  )
}
