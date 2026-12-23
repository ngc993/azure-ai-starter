# Text API

ASP.NET Core API for text responses, conversation history, attachments, profiles
and agent administration. See [CONVERSATIONS.md](CONVERSATIONS.md) for API behavior
and configuration requirements.

## Project layout

- `Program.cs`: application startup, service registration, authentication,
  authorization, middleware and endpoint module registration.
- `Endpoints/`: route registration and handlers grouped by identity, settings,
  profiles, agents, conversations, attachments and text generation.
- `Storage/`: blob storage adapters for conversation attachments and profile photos.
- `Security/`: administrator group configuration and request identity helpers.
- `Settings/`: environment-scoped chat settings service.
- `Properties/`: local launch profiles.

Endpoint modules expose `Map...Endpoints` extension methods called from
`Program.cs`. Authentication policies remain configured at startup; endpoint
modules retain their route authorization requirements. Request identity helpers
derive conversation ownership from authenticated claims.

Source files retain the `AI.Enterprise.TextApi` namespace. The SDK project includes
source files in these folders automatically. Hosting configuration and the
project file remain at the project root.
