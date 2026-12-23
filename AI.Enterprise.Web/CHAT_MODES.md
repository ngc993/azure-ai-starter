# Chat modes

The mode selector separates saved text and voice histories and starts a fresh voice session when the mode changes. Text conversations are stored in Foundry. Voice transcripts can be saved to Foundry after a session and restored as context in a later voice session. Text and voice do not share a conversation. Switching mode closes the active voice session; save any transcript first if it should be retained.

The APIs require an explicit mode: conversation creation and POST /api/text accept work or personal in the mode field; list, read, and delete requests and the voice WebSocket use the mode query parameter. Stored conversations are filtered and checked by their mode and owner metadata. Older conversations without matching metadata are not displayed or accessible through these endpoints. The realtime voice WebSocket does not currently enforce application authentication and must be protected at the hosting boundary.

WORK_MCP_URL identifies the Work MCP server, which exposes the allowlisted
`get_utc_time` tool. PERSONAL_MCP_URL identifies the separate Personal MCP server,
which exposes `get_daily_wellbeing_tip`. Both APIs use the shared Toolbox executor
and registry, with direct `/mcp` communication by default in Development and
Production. Remote discovery never automatically exposes additional tools.
`ToolPolicy` and mode permissions are enforced for every invocation.

Azure Dev Tunnels and Foundry development MCP toolboxes are optional, disabled by
default, and require `Toolbox:UseDevelopmentMcp=true` in AppHost for a local
Development run. Their anonymous ports are only for the current non-sensitive
demo tools. The shared provider validates approval policies and the exact tunnel
URL before invoking an optional Foundry MCP tool. See
`../AI.Enterprise.Toolbox/README.md` for configuration and security boundaries.
Personal mode uses a Foundry Toolbox web-search tool for both text and voice. Text response details record attempted searches. Toolbox results, including citation metadata, are returned to the model for its answer; link rendering depends on the model's response. Availability depends on the toolbox, region, identity permissions, and subscription policy. Web search may incur charges and sends queries to Microsoft web grounding services.

Work instructions ask the model to answer only from work tools and do not expose the personal search tool. Model instructions alone cannot guarantee that generated answers contain only information from tool results. The application does not yet enforce answer provenance and must not be relied on as a security boundary or used for sensitive enterprise information without further controls.

## Attachment response input

The streaming endpoint stores a user message and its attachment content in the
Foundry conversation before generating the response. It binds the uploaded files
to that message and emits the existing `accepted` event at that point.

Generation must then continue from the stored conversation with an explicit
empty Responses API `input` array, without appending the same user message again.
The attachment path supplies a fresh `CreateResponseOptions(model, [])` through
the Agent Framework run's `ChatOptions.RawRepresentationFactory`. The SDK's
explicit-input constructor uses a concrete list rather than an unset collection;
normal SDK conversion still supplies any subsequent tool-result input items.
The constructor is defined in the pinned
[OpenAI SDK source](https://github.com/openai/openai-dotnet/blob/edc1b51f9138375a16fc078b9ce175de76529136/src/Custom/Responses/CreateResponseOptions.cs).

Text-only requests retain their normal user-message input. Interrupted-response
feedback displays the retry guidance once. Approved regression tests inspect the
actual SDK request JSON for the empty input, conversation reference, subsequent
tool outputs and fresh messages. Frontend tests confirm that an interrupted
accepted attachment message stays in history and the retry guidance appears once.
These tests use in-memory responses and do not invoke Azure models.
