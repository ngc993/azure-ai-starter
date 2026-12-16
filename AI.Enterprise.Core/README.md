# Core library

Shared application models and rules live in this library without dependencies on
hosting, transport, or external infrastructure. The namespace remains
`AI.Enterprise.Core` across folders.

- `Agents`: agent definitions, configuration rules, eligibility, and repository contract.
- `Attachments`: attachment models, limits, content validation, and repository contract.
- `Contracts`: request contracts shared with the text API.
- `Conversations`: conversation modes, ownership, messages, metadata, and metadata repository contract.
- `Tools`: tool invocation metadata and mode-based access policy.
- `Users`: account preferences, partial-update validation, and repository contract.

Infrastructure implementations and HTTP-specific processing belong in their
respective service projects. Add shared rules here when they are independent of
those implementations.
