CREATE TABLE conversation_message_metadata (
    conversation_id text NOT NULL,
    message_id text NOT NULL,
    agent_id text NOT NULL,
    agent_name text NOT NULL,
    deployment_name text,
    tools jsonb NOT NULL,
    agent_icon text,
    PRIMARY KEY (conversation_id, message_id)
);

CREATE TABLE conversation_attachments (
    id uuid PRIMARY KEY,
    conversation_id text NOT NULL,
    mode text NOT NULL CHECK (mode IN ('work', 'personal')),
    filename text NOT NULL,
    content_type text NOT NULL,
    size_bytes bigint NOT NULL CHECK (size_bytes > 0),
    message_id text,
    created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX conversation_attachments_conversation_idx ON conversation_attachments (conversation_id, mode);
