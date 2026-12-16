import { useEffect, useRef, useState } from 'react'
import type { Mode } from './types'
import { apiFetch } from './apiFetch'

export type ConversationSummary = { id: string; title: string; createdAt: number }
type Kind = 'text' | 'voice'
type Lists = Record<Mode, ConversationSummary[]>

export function useConversationHistory(kind: Kind, mode: Mode) {
  const [lists, setLists] = useState<Lists>(() => ({ work: [], personal: [] }))
  const current = useRef(lists)
  const revisions = useRef<Record<Mode, number>>({ work: 0, personal: 0 })
  const [errors, setErrors] = useState<Record<Mode, string>>({ work: '', personal: '' })
  const [loading, setLoading] = useState<Record<Mode, boolean>>({ work: true, personal: true })
  const [refreshVersion, setRefreshVersion] = useState(0)

  function refresh() {
    revisions.current.work++
    revisions.current.personal++
    current.current = { work: [], personal: [] }
    setLists(current.current)
    setRefreshVersion((value) => value + 1)
  }

  function update(updater: (items: ConversationSummary[]) => ConversationSummary[]) {
    const items = updater(current.current[mode])
    revisions.current[mode]++
    current.current = { ...current.current, [mode]: items }
    setLists(current.current)
  }

  useEffect(() => {
    const controller = new AbortController()
    setLoading((previous) => ({ ...previous, [mode]: true }))
    const revision = revisions.current[mode]
    const url = kind === 'voice' ? '/api/conversations/voice' : '/api/conversations'
    apiFetch(`${url}?mode=${mode}`, { signal: controller.signal }).then(async (response) => {
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      const items = await response.json() as ConversationSummary[]
      if (controller.signal.aborted) return
      setLoading((previous) => ({ ...previous, [mode]: false }))
      if (revision !== revisions.current[mode]) return
      current.current = { ...current.current, [mode]: items }
      setLists(current.current)
      setErrors((previous) => ({ ...previous, [mode]: '' }))
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) {
        setLoading((previous) => ({ ...previous, [mode]: false }))
        setErrors((previous) => ({ ...previous, [mode]: `Unable to refresh history: ${String(error)}` }))
      }
    })
    return () => controller.abort()
  }, [kind, mode, refreshVersion])

  return { conversations: lists[mode], update, refresh, error: errors[mode], loading: loading[mode] }
}
