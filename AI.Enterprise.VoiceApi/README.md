# Voice API

ASP.NET Core WebSocket API for realtime voice conversations and transcription.
See [REALTIME.md](REALTIME.md) for protocol, configuration and access requirements.

## Project layout

- `Program.cs`: application startup, shared tool registration, telemetry setup,
  middleware and endpoint registration.
- `Endpoints/`: realtime voice and transcription WebSocket request handlers.
- `Realtime/`: the bidirectional realtime session bridge and protocol handling.
- `Diagnostics/`: voice session activity sources and metrics.
- `Properties/`: local launch profiles.

Tool execution remains in `AI.Enterprise.Toolbox`; the realtime bridge adapts the
voice protocol to its shared registry and executor.

Source files retain the `AI.Enterprise.VoiceApi` namespace, including the internal
types accessible to the existing test project. The SDK project includes source
files in these folders automatically. Hosting configuration and the project file
remain at the project root.
