import { StrictMode } from 'react'
import { defaultTheme, Provider } from '@adobe/react-spectrum'
import { createRoot } from 'react-dom/client'
import './index.css'
import './shared/ui/tokens.css'
import { RouterProvider } from 'react-router/dom'
import { router } from './routing/router'
import { AuthenticationGate } from './features/profile/AuthenticationGate'
import { GraphProfileProvider } from './features/profile/GraphProfile'
import { UserPreferencesProvider } from './features/settings/UserPreferencesProvider'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Provider theme={defaultTheme} colorScheme="light" locale="en-US"><AuthenticationGate><GraphProfileProvider><UserPreferencesProvider><RouterProvider router={router} /></UserPreferencesProvider></GraphProfileProvider></AuthenticationGate></Provider>
  </StrictMode>,
)
