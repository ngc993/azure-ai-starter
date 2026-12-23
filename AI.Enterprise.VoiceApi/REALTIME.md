# Realtime voice

The AppHost configures a Global Standard deployment named `voice-realtime` for `gpt-realtime-2.1-mini`, version `2026-07-07`. Azure subscription access, quota, a supported region, and permission to use the model are required. The Voice API and text services use the centrally configured application credential: Azure CLI in Development, and a user-assigned managed identity in other environments by default. Sign in with `az login` for local development, or select `VisualStudio` and sign in to Visual Studio. The AppHost production publish creates and attaches an identity and supplies its client ID; run publishing with `DOTNET_ENVIRONMENT=Production` to load the production settings. When deploying outside that flow, configure `Azure:ApplicationCredential:ManagedIdentityClientId` or `AZURE_CLIENT_ID`, assign the identity to the service, and grant it access to Foundry. `Azure:ApplicationCredential:Source` can select `AzureCli`, `VisualStudio`, or `ManagedIdentity`; `Azure:ApplicationCredential:TenantId`, falling back to `Foundry:TenantId`, selects the tenant for Azure CLI or Visual Studio. These settings are independent of Aspire's local provisioning credential.

The web page provides a voice interface with connection and microphone controls, a microphone activity indicator, and conversation history. Allow microphone access, speak, and end the session before selecting **Save transcript**. The Text API stores these text transcripts as separate Foundry conversations. Select a past voice conversation to read it, start a new Realtime session with its saved text as context, or delete it. Audio is not stored. Transcriptions can be inaccurate or unavailable, and interrupted assistant responses are represented by a marker. Unsaved transcripts are lost on reload or mode change. Microphone access requires a secure browser context (HTTPS or localhost). The Voice API relays Realtime JSON events over `GET /api/voice/realtime?mode=work` or `?mode=personal`; each connection creates a separate upstream session.

The AppHost declares a Global Standard deployment named `mai-transcribe-2-streaming` for `MAI-Transcribe-2-Streaming` version `2026-08-06` and references it from the Voice API. The Voice API takes the endpoint and deployment name from the Aspire connection string `mai-transcribe-2-streaming` and connects to the MAI Realtime API. A standalone Voice API must provide that connection string with `EndpointAIInference` and `Deployment`. The existing Entra credential must have access to the Foundry resource. The browser sends the same microphone audio to both services; transcripts arrive incrementally and a commit is sent when the Realtime model detects the end of speech. Ending the session before a final transcript arrives marks it as incomplete. Transcription is preview and can incur separate charges. Microsoft lists retirement of MAI-Transcribe-2-Streaming version 2026-08-06 on 2026-12-04; verify availability of the model for your resource and region before provisioning.

Server-side voice activity detection interrupts an active response when the user speaks. The browser stops queued audio and truncates the assistant item to the portion already played. The microphone can also be muted during a session. A realtime session uses its own conversation and does not use the database-configured specialist router.

In Work mode the Voice API exposes `get_utc_time`; in Personal it exposes
`get_daily_wellbeing_tip` and Foundry Toolbox `search_web`. The shared Toolbox
registry supplies the function names, descriptions and schemas. The shared
executor enforces ToolPolicy, validates arguments, executes tools and normalizes
results. Direct MCP is the default in Development and Production; development
Foundry MCP toolboxes and tunnels require an explicit AppHost opt-in.

Voice tools remain independent of agent settings. Disable an individual tool
with `Voice:Tools:<application-tool-name>:Enabled=false`. A direct MCP tool is
omitted if its server URL is absent. Defaults are 15-second MCP and 45-second web
search timeouts; override seconds through `Tools:Timeouts:<tool-name>`. Caller
cancellation closes the invocation. Errors use the same safe output as Text.
Structured tool results and citations are preserved in the function-call output.

Aspire's shared OpenTelemetry pipeline exports tool spans and metrics from
`AI.Enterprise.Toolbox` for both channels. The Voice API retains
`AI.Enterprise.VoiceApi.Realtime` session spans, session counters and session
duration histograms. Tool signals include name, provider, mode, channel and
outcome, without arguments, results, tokens, audio or transcripts. See
`../AI.Enterprise.Toolbox/README.md` for lifecycle, optional tunnel compatibility,
approval policies, authentication gaps and the separate Entra hardening phase.
For example, after receiving `session.created`, a client may send a `session.update` event to configure the session, then stream base64-encoded audio in `input_audio_buffer.append` events. With server-side voice activity detection, the service detects turns and emits response events including `response.output_audio.delta`. The documented PCM format is headerless mono PCM16 at 24 kHz. Handle the service's other events, including `error`, and close the WebSocket when finished. Consult the Realtime API documentation for the complete event schema and supported options.

The endpoint currently has no application-level authentication or origin restrictions. Restrict access at the hosting boundary before exposing it to untrusted clients; each connection can consume Azure resources.

References:

- https://learn.microsoft.com/en-us/azure/foundry/openai/how-to/realtime-audio-websockets
- https://learn.microsoft.com/en-us/azure/foundry/openai/concepts/realtime-2
