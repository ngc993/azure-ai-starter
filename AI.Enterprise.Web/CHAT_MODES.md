# Chat modes

The mode selector separates saved text and voice histories and starts a fresh voice session when the mode changes. Text conversations are stored in Foundry. Voice transcripts can be saved to Foundry after a session and restored as context in a later voice session. Text and voice do not share a conversation. Switching mode closes the active voice session; save any transcript first if it should be retained.

The APIs require an explicit mode: conversation creation and POST /api/text accept work or personal in the mode field; list, read, and delete requests and the voice WebSocket use the mode query parameter. Stored conversations are filtered and checked by their mode metadata. Older conversations without mode metadata are not displayed or accessible through these endpoints. No authentication or user-level access control is implemented; clients with access can choose either mode and supply voice context.

WORK_MCP_URL identifies the work MCP server, which exposes the allowlisted `get_utc_time` tool. PERSONAL_MCP_URL identifies the separate personal MCP server, which exposes the allowlisted `get_daily_wellbeing_tip` tool. Aspire supplies both endpoints. Other MCP tools are not discovered automatically. The personal tool returns one of a small set of general tips based on the UTC day of the year.

PERSONAL_SEARCH_URL is the URL of an HTTP(S) search endpoint. Both APIs issue a GET request with the query in the q parameter and pass its response body to the model. Configure an endpoint that accepts this contract; no credentials or provider-specific response parsing are implemented. Configure the value in AppHost configuration or its environment before starting Aspire.

Work instructions ask the model to answer only from work tools and do not expose the personal search tool. Model instructions alone cannot guarantee that generated answers contain only information from tool results. The application does not yet enforce answer provenance and must not be relied on as a security boundary or used for sensitive enterprise information without further controls.
