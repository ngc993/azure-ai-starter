CREATE TABLE application_settings (
    key text NOT NULL,
    environment text NOT NULL DEFAULT '',
    value text NOT NULL,
    PRIMARY KEY (key, environment)
);

CREATE TABLE agent_definitions (
    environment text NOT NULL,
    id text NOT NULL,
    definition jsonb NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY (environment, id),
    CHECK (definition->>'Id' IS NOT NULL AND definition->>'Id' = id)
);
