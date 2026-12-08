# Realtime voice

The AppHost configures a Global Standard deployment named `voice-realtime` for `gpt-realtime-2.1-mini`, version `2026-07-07`. Azure subscription access, quota, a supported region, and permission to use the model are required. The Voice API uses the deployment connection provided by Aspire and authenticates with Microsoft Entra ID. It uses the same `Foundry:CredentialSource` and `Foundry:TenantId` settings as the existing agents.

The web page provides a voice interface with connection and microphone controls, a microphone activity indicator, and conversation history. Allow microphone access, speak, and end the session before selecting **Save transcript**. The Text API stores these text transcripts as separate Foundry conversations. Select a past voice conversation to read it, start a new Realtime session with its saved text as context, or delete it. Audio is not stored. Transcriptions can be inaccurate or unavailable, and interrupted assistant responses are represented by a marker. Unsaved transcripts are lost on reload. Microphone access requires a secure browser context (HTTPS or localhost). The Voice API relays Realtime JSON events over `GET /api/voice/realtime`; each connection creates a separate upstream session.

The AppHost declares a Global Standard deployment named `mai-transcribe-2-streaming` for `MAI-Transcribe-2-Streaming` version `2026-08-06` and references it from the Voice API. The Voice API takes the endpoint and deployment name from the Aspire connection string `mai-transcribe-2-streaming` and connects to the MAI Realtime API. A standalone Voice API must provide that connection string with `EndpointAIInference` and `Deployment`. The existing Entra credential must have access to the Foundry resource. The browser sends the same microphone audio to both services; transcripts arrive incrementally and a commit is sent when the Realtime model detects the end of speech. Ending the session before a final transcript arrives marks it as incomplete. Transcription is preview and can incur separate charges. Microsoft lists retirement of MAI-Transcribe-2-Streaming version 2026-08-06 on 2026-12-04; verify availability of the model for your resource and region before provisioning.

Server-side voice activity detection interrupts an active response when the user speaks. The browser stops queued audio and truncates the assistant item to the portion already played. The microphone can also be muted during a session. A realtime session uses its own conversation and does not use the database-configured specialist router.

The Voice API exposes the `get_utc_time` function to the realtime model and invokes the existing MCP server only when the model requests it. It returns tool errors to the model without exposing exception details. The tool is fixed to this allowlisted function; changes to agent settings do not control the realtime session's tools. The MCP request has a 15-second timeout.

Aspire's shared OpenTelemetry configuration captures HTTP, runtime, and MCP instrumentation. The Voice API also emits `AI.Enterprise.VoiceApi.Realtime` session and tool spans, session and tool counters, and duration histograms. These custom signals do not include audio, transcripts, or tool arguments. With Aspire running, inspect traces and metrics in the dashboard.

For example, after receiving `session.created`, a client may send a `session.update` event to configure the session, then stream base64-encoded audio in `input_audio_buffer.append` events. With server-side voice activity detection, the service detects turns and emits response events including `response.output_audio.delta`. The documented PCM format is headerless mono PCM16 at 24 kHz. Handle the service's other events, including `error`, and close the WebSocket when finished. Consult the Realtime API documentation for the complete event schema and supported options.

The endpoint currently has no application-level authentication or origin restrictions. Restrict access at the hosting boundary before exposing it to untrusted clients; each connection can consume Azure resources.

References:

- https://learn.microsoft.com/en-us/azure/foundry/openai/how-to/realtime-audio-websockets
- https://learn.microsoft.com/en-us/azure/foundry/openai/concepts/realtime-2
