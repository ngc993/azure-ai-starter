# Chat modes

The mode selector separates the displayed text histories and starts a fresh voice session when the mode changes. Text history is held in the browser until the page is reloaded; voice history belongs to its current realtime session. Text and voice do not share a conversation.

The APIs require an explicit mode: POST /api/text accepts work or personal in the mode field, and the voice WebSocket uses the mode query parameter. No authentication or user-level access control is implemented.

WORK_MCP_URL identifies the work MCP server, which exposes the allowlisted `get_utc_time` tool. PERSONAL_MCP_URL identifies the separate personal MCP server, which exposes the allowlisted `get_daily_wellbeing_tip` tool. Aspire supplies both endpoints. Other MCP tools are not discovered automatically. The personal tool returns one of a small set of general tips based on the UTC day of the year.

PERSONAL_SEARCH_URL is the URL of an HTTP(S) search endpoint. Both APIs issue a GET request with the query in the q parameter and pass its response body to the model. Configure an endpoint that accepts this contract; no credentials or provider-specific response parsing are implemented. Configure the value in AppHost configuration or its environment before starting Aspire.

Work instructions ask the model to answer only from work tools and do not expose the personal search tool. Model instructions alone cannot guarantee that generated answers contain only information from tool results. The application does not yet enforce answer provenance and must not be relied on as a security boundary or used for sensitive enterprise information without further controls.
