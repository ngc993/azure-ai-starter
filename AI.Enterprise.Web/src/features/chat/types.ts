export type Conversation = { id: string; title: string; createdAt: number }
export type AvailableAgent = { id: string; name: string; description: string; icon: string }
export type MessageMetadata = {
  agentId: string
  agentName: string
  agentIcon?: string | null
  deploymentName: string | null
  tools: { name: string; succeeded: boolean }[]
}
export type AttachmentInfo = { id: string; name: string; contentType: string; size: number }
export type DraftAttachment = { key: string; file: File; uploaded?: AttachmentInfo }
export type ChatMessage = { id: string; role: 'user' | 'assistant'; text: string; metadata?: MessageMetadata | null; attachments?: AttachmentInfo[] }
