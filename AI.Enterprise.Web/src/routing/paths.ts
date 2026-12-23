export const workspacePaths = {
  chat: '/chat',
  voice: '/voice',
  settings: '/settings',
  admin: '/admin',
} as const

export type WorkspaceView = keyof typeof workspacePaths

export function isWorkspaceView(value: string | undefined): value is WorkspaceView {
  return value !== undefined && Object.hasOwn(workspacePaths, value)
}
