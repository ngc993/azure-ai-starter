import { createBrowserRouter, Navigate } from 'react-router'
import App from '../App'
import { AdminPage, ChatPage, NotFoundPage, PreferencesPage } from './WorkspacePages'
import { workspacePaths } from './paths'

// The shell owns conversation state and keeps voice mounted across page changes.
export const router = createBrowserRouter([
  {
    id: 'workspace',
    path: '/',
    Component: App,
    children: [
      { index: true, element: <Navigate to={workspacePaths.chat} replace /> },
      { id: 'chat', path: workspacePaths.chat, Component: ChatPage },
      { id: 'voice', path: workspacePaths.voice, element: null },
      { id: 'settings', path: workspacePaths.settings, Component: PreferencesPage },
      { id: 'admin', path: workspacePaths.admin, Component: AdminPage },
      { id: 'not-found', path: '*', Component: NotFoundPage },
    ],
  },
])
