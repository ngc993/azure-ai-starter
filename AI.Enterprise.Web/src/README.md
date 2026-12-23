# Frontend structure

The application is organized by feature. Keep each feature's UI, state, types, API calls and styles together as it grows.

- `App.tsx` is the persistent workspace shell and owns the shared conversation state and mode.
- `routing/` defines browser routes, page components and the typed outlet context.
- `features/chat` owns text conversations, message composition and their state.
- `features/voice` owns realtime voice sessions and transcript history.
- `features/agents` owns the agent settings screen.
- `shared` contains types used across features.
- `index.css` contains the workspace shell and responsive layout rules.

Voice stays mounted while navigating within the workspace so an active session or an unsaved transcript is not lost. Changing conversation mode creates a new voice session.

## Browser routing

The authenticated workspace uses React Router with browser history:

| Address | Page |
| --- | --- |
| `/` | Redirects to `/chat`, replacing the initial history entry. |
| `/chat` | Text conversations. |
| `/voice` | Realtime voice and transcript history. |
| `/settings` | Profile, preferences and account settings. |
| `/admin` | Agent administration, subject to the existing administrator access check. |
| Any other address | Page not found, with a link back to chat. |

Navigation links support direct access, opening in a new tab and browser Back/Forward.
Mode still follows the authenticated account preferences and workspace mode control;
conversation IDs and agent editor tabs are not encoded in these page URLs.
The shell keeps chat state and voice mounted when switching pages. New conversation
from another page resets chat only after navigation is accepted.

Leaving administration with unsaved edits requires confirmation, including history
navigation. Saving agent settings or deleting conversation history blocks page changes.
Reloading or closing the tab warns while edits, saving, deletion or a live voice session
are pending. Route changes update the document title and move keyboard focus to the
workspace content. Client routes do not replace API authorization checks.

Vite serves the SPA for direct page requests during development. The published Nginx
configuration already falls back to `index.html` for client routes; retain this behavior
on other hosts. API proxy routes and the MSAL `/redirect.html` bridge remain separate.

## Design system

React Spectrum provides the application theme and accessible form controls. The shared UI folder contains locally owned, shadcn-style components built on Radix primitives; mode selection is the first example. Shared CSS variables define the workspace palette and Lucide supplies icons. Add reusable controls in shared/ui and feature-specific presentation inside its slice.

Workspace color roles live in shared/ui/tokens.css. Shared neutral tokens supply white surfaces to custom components and Spectrum controls; semantic mode accents distinguish Work and Personal. Use semantic roles in feature styles instead of literal colors.

## Microsoft Entra profile and preferences

Azure service credentials are selected centrally by `AI.Enterprise.ServiceDefaults`. Application settings are loaded from PostgreSQL; secrets are read separately from Key Vault; see `AI.Enterprise.AppHost/CONFIGURATION.md` for bootstrap and current infrastructure-secret limitations. Text and voice services use `AzureCliCredential` by default in Development; run `az login` for the target tenant before starting Aspire, or select `VisualStudio` and sign in to Visual Studio. In other environments they default to user-assigned managed identity and require its client ID through `Azure:ApplicationCredential:ManagedIdentityClientId` or `AZURE_CLIENT_ID`. `Azure:ApplicationCredential:Source` can explicitly select `AzureCli`, `VisualStudio`, or `ManagedIdentity`; `Azure:ApplicationCredential:TenantId` optionally selects the Azure CLI or Visual Studio tenant, falling back to `Foundry:TenantId`. Configure these settings on the AppHost to forward them to both APIs, or directly on standalone services. Environment variables use double underscores, for example `Azure__ApplicationCredential__ManagedIdentityClientId`.

For a production publish, run the AppHost with `DOTNET_ENVIRONMENT=Production` so `appsettings.Production.json` enables `Azure:ProvisionApplicationIdentity`. Aspire then declares a new shared user-assigned identity, attaches it to the Text and Voice API container apps, and passes its generated client ID to both APIs. The identity receives the Foundry User and Cognitive Services OpenAI User roles on the Foundry account and Storage Blob Data Contributor on the storage account. The publishing principal must be allowed to create managed identities, attach them to the apps, and create role assignments. The identity and permissions are created during deployment, not by starting the development AppHost. If `Azure:ProvisionApplicationIdentity` is disabled or the services are deployed outside Aspire, configure and assign an identity and its permissions separately.

The Blob integration uses the application credential when connecting via a service URI; an explicit storage connection string takes precedence, including for the Azurite emulator. Aspire local provisioning has a separate `Azure:CredentialSource` setting, which defaults to `AzureCli` in the AppHost's development configuration and can be overridden normally. These service credentials are separate from the Microsoft account used to sign into the web application.

The sidebar can display the active Microsoft Entra account using MSAL Browser. Aspire provisions single-tenant SPA and API registrations. Aspire derives the SPA redirect URI from the browser-facing frontend endpoint, including the allocated port, and registers both `/redirect.html` and the origin for sign-out. In local runs the dashboard uses `localhost` for the frontend because Entra requires HTTPS for other hosts. Open the frontend using the URL displayed in the dashboard. The redirect bridge must be served without a Cross-Origin-Opener-Policy header.

The SPA registration declares Microsoft Graph's delegated `User.Read` permission. With the signed-in user's consent, the frontend reads `/me` for name, email, job title, department, office location, city and country, and `/me/photo/$value` for the profile photo. Settings displays the available profile location; in personal mode the city can be used to suggest a local prompt. The suggestion remains an editable draft until the user sends it. These profile locations come from the directory and may not reflect the user's current physical location; the app does not request device GPS. If consent is required, Settings offers a profile connection action; if the photo or Graph is unavailable, the UI falls back to the signed-in account details. Profile details are kept in the current browser session and are not automatically sent to the chat API or model. Graph access depends on tenant consent and policy; the AppHost declares the permission but does not grant administrator consent.

In Settings, users can upload a PNG, JPEG, or WebP profile photo of up to 2 MB. This app-specific photo appears in the sidebar and is synchronized across devices; it does not change the Microsoft account photo. Removing it restores the Microsoft photo, or initials when no Microsoft photo is available. The Text API stores the image in the private `profile-photos` blob container using the existing `attachments` storage connection. The photo endpoints require the delegated API scope and use the validated Entra tenant and user object IDs to isolate each user's image; administrator group membership is not required. The frontend may ask for API consent before enabling photo sync, subject to tenant policy. Uploading a replacement overwrites the existing image, and removing it deletes the blob, subject to any storage retention or soft-delete configuration.

The AppHost creates Entra registrations using the Aspire Entra ID integration. The Text API supplies the public SPA client ID, tenant ID, and delegated API scope at runtime through `/api/identity/config`, so the same frontend image can run in different environments. Aspire updates the SPA redirect URI when the local frontend port changes. The workspace opens only after MSAL restores an account or the user signs in with Microsoft. If identity configuration is unavailable, the sign-in screen stays closed to the workspace and provides a retry action. Sign-out is available in Settings and returns to the sign-in screen. The sign-in and sign-out controls use Microsoft redirects. Standalone frontend builds may instead use `VITE_ENTRA_CLIENT_ID`, `VITE_ENTRA_TENANT_ID`, and `VITE_ENTRA_API_SCOPE`.

The Text API requires the delegated API scope for text and voice conversation history, attachments, and text generation, and checks the owner derived from the validated Entra tenant and user object IDs on every operation. Conversations created before owner metadata was introduced remain in Foundry but are not exposed through the application; they cannot be automatically assigned to a user. The browser keeps history lists in memory for the active session and removes the old shared local-storage cache. The live Voice API relay is separate and does not currently enforce application authentication; restrict access to that service at the hosting boundary. Azure Foundry and storage permissions remain separate from application authorization.

The default conversation mode is stored in this browser's local storage and is applied when the application is next opened. It is shared by users of the same browser profile and is not synchronized to Microsoft Entra.

Preferences offers a confirmed action to delete the signed-in user's conversations for selected modes (Work and/or Personal) and types (Text and/or Voice), including associated attachments. It lists each selected history and uses the existing authenticated per-conversation delete endpoints, which enforce ownership. Conversations without owner metadata are not included. If an open conversation is removed, its unsaved transcript or draft attachments are discarded. The operation is not transactional: it reports any failures and can be retried; conversations created concurrently in another session after the lists are loaded are not included. Foundry and Azure Storage retention and soft-delete policies still apply.

Settings also controls workspace transition animations. By default they follow the device's reduced-motion preference; users can explicitly enable or reduce them for this browser. The preference is stored locally.

The text composer supports dictation through the Voice API transcription WebSocket and the existing MAI transcription deployment. Microphone access requires HTTPS or localhost. Stop dictation to add the transcript to the draft; the user reviews and sends it separately. Changing conversation or leaving the chat stops an active dictation. The transcription service requires the configured Azure deployment and may incur costs.

Each assistant message provides response details when available and a read-aloud control using the browser's speech synthesis service. Playback availability, voices, language selection, and whether speech is processed locally depend on the browser and operating system. Playback stops when changing conversations, leaving the chat, starting dictation, or activating voice mode.

Text responses are requested in Markdown and rendered with CommonMark and GitHub-flavored Markdown support. Raw HTML and embedded images are not rendered. User messages remain plain text; existing plain-text responses remain readable. Voice conversations remain spoken audio and transcripts.

In text chat, typing `@` opens the enabled specialist list for the current Work or Personal mode. Each specialist belongs to exactly one mode, editable by administrators in its profile. Existing specialists are assigned to Work when the database is upgraded; a separate Personal Assistant is seeded for Personal without overwriting existing agent settings. The internal router is shared, but routes only among enabled specialists for the current mode. Selecting an agent targets subsequent messages in the current open conversation until the selection is cleared; opening another conversation, starting a new one, or changing mode returns to automatic routing. The server rejects an unknown, disabled, non-specialist, or wrong-mode agent. If no specialist is enabled for a mode, the request fails with an availability message. Voice sessions use their separate configuration and do not use this specialist router.

Agent settings list only text model deployments exposed by the AppHost. The Middleware section exposes the greeting middleware as an independent toggle; agent enablement and MCP tool availability remain under Capabilities.

Agent profiles include a choice from a fixed set of icons. Icons are stored with agent settings; existing agents receive the default icon. The chosen icon is shown in agent cards, the chat agent picker, and responses with agent metadata. Response icons reflect the agent's current icon; messages without agent metadata use the default.

Text chat attachments are selected in the composer and uploaded when a message is sent. Up to three files are supported: PDF, PNG, JPEG, WebP (5 MB each), and UTF-8 TXT, Markdown, CSV, JSON, or log files (1 MB each). File names are shown in the message history and can be downloaded through the Text API. An attachment without a typed question is sent with a request to review it. PDF and image understanding requires a compatible vision deployment. Files are forwarded to Foundry as model input and can increase token usage and costs.

The AppHost models an Azure Storage account with Blob Storage; local runs use Azurite with a persistent data volume, while published deployments use Azure Storage. The Text API stores blobs in a private `chat-attachments` container and stores attachment-to-message references in `agentdb`. Removing a previously uploaded draft and deleting a conversation also delete the corresponding blobs; draft cleanup is best effort, and abandoned uploads may require operational cleanup. Storage access and retention in Foundry are separate. A failed submission may already have created a conversation message; inspect history before retrying.

Attachment upload, download, and deletion require an authenticated user who owns the associated conversation. This does not replace access controls on the underlying storage account.


## Agent administration

User preferences and agent administration are separate Settings sections selected from the sidebar. Admin appears only after the Text API verifies the signed-in user's access token and membership in the configured Entra group. Agent listing, deployment listing, and updates all require this authorization; the limited list of enabled specialists used by chat remains public.

The AppHost creates the API and SPA registrations and their service principals with the Aspire Entra ID integration. The API registration exposes the delegated `access_as_user` scope, requests v2 access tokens, and includes security group IDs in the `groups` claim. The SPA registration declares permission to that scope. Aspire declares the permission but does not grant consent; consent depends on tenant policy.

Configure the following AppHost setting through user secrets or environment variables:

- `Identity:AdminGroupId`: object ID of the security group allowed to administer agents.

The API and SPA client IDs, tenant ID, and scope URI are generated and forwarded by Aspire; do not supply client IDs from existing registrations. The Text API supplies the public settings to the SPA at runtime. The integration package is a preview and local provisioning requires an Azure subscription, Azure CLI with Bicep, and permissions to create applications and service principals in the target tenant. Review the Aspire dashboard for the created registrations. The AppHost does not create the administrator group or grant user membership.

If consent is required, a signed-in user can authorize the API from Settings. Administration is disabled when the administrator group is missing or invalid. The API denies access when the required group is absent from the token, including Entra group-overage tokens; Microsoft Graph group lookup is not configured. Changes to group membership take effect when a new access token is issued.

Agent access selection uses Graph group-name autocomplete with the delegated
GroupMember.Read.All permission, configured by the AppHost on the web identity.
Tenant administrator consent is required after provisioning the permission.
Search and selected-name resolution are implemented in features/agents/graphGroups.ts;
GroupPicker.tsx uses the existing Spectrum ComboBox and MSAL popup consent.
Group IDs remain the persisted access-policy values.
