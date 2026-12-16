import type { Mode } from '../../shared/types'

export type ConversationKind = 'text' | 'voice'
export type ConversationDeletionSelection = { modes: Mode[]; kinds: ConversationKind[] }
