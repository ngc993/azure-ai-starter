CREATE TABLE user_preferences (
    tenant_id uuid NOT NULL,
    user_id uuid NOT NULL,
    default_mode text NOT NULL DEFAULT 'work' CHECK (default_mode IN ('work', 'personal')),
    motion text NOT NULL DEFAULT 'system' CHECK (motion IN ('system', 'full', 'reduced')),
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, user_id)
);
