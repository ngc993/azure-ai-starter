# Realtime voice

The AppHost configures a Global Standard deployment named `voice-realtime` for `gpt-realtime-2.1-mini`, version `2026-07-07`. Azure subscription access, quota, a supported region, and permission to use the model are required. The Voice API uses the deployment connection provided by Aspire and authenticates with Microsoft Entra ID. It uses the same `Foundry:CredentialSource` and `Foundry:TenantId` settings as the existing agents.

The web page provides a voice interface with connection and microphone controls, a microphone activity indicator, and a session conversation history. Allow microphone access, speak, and use the end button to close the session. Assistant captions appear as they arrive; user voice messages are marked without a transcript. Microphone access requires a secure browser context (HTTPS or localhost). The Voice API relays Realtime JSON events over `GET /api/voice/realtime?mode=work` or `?mode=personal`; each connection creates a separate upstream session. The separate Text API handles text messages.

Server-side voice activity detection interrupts an active response when the user speaks. The browser stops queued audio and truncates the assistant item to the portion already played. The microphone can also be muted during a session. A realtime session uses its own conversation and does not use the database-configured specialist router.

In work mode the Voice API exposes `get_utc_time` from the work MCP server. In personal mode it exposes `get_daily_wellbeing_tip` from the separate personal MCP server and `search_web` from the configured search endpoint. MCP servers are contacted only when the model requests an allowlisted tool. Tool errors are returned without exception details. Agent settings do not control the realtime session's tools. MCP requests have a 15-second timeout. See `AI.Enterprise.Web/CHAT_MODES.md` for configuration and limitations.

Aspire's shared OpenTelemetry configuration captures HTTP, runtime, and MCP instrumentation. The Voice API also emits `AI.Enterprise.VoiceApi.Realtime` session and tool spans, session and tool counters, and duration histograms. These custom signals do not include audio, transcripts, or tool arguments. With Aspire running, inspect traces and metrics in the dashboard.

For example, after receiving `session.created`, a client may send a `session.update` event to configure the session, then stream base64-encoded audio in `input_audio_buffer.append` events. With server-side voice activity detection, the service detects turns and emits response events including `response.output_audio.delta`. The documented PCM format is headerless mono PCM16 at 24 kHz. Handle the service's other events, including `error`, and close the WebSocket when finished. Consult the Realtime API documentation for the complete event schema and supported options.

The endpoint currently has no application-level authentication or origin restrictions. Restrict access at the hosting boundary before exposing it to untrusted clients; each connection can consume Azure resources.

References:

- https://learn.microsoft.com/en-us/azure/foundry/openai/how-to/realtime-audio-websockets
- https://learn.microsoft.com/en-us/azure/foundry/openai/concepts/realtime-2
