-- Enterprise Chat with PDF Platform
-- PostgreSQL + pgvector DDL
-- Target: PostgreSQL 16/17 with pgvector extension

BEGIN;

CREATE EXTENSION IF NOT EXISTS vector;
CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE EXTENSION IF NOT EXISTS citext;

-- =========================================================
-- ENUM TYPES
-- =========================================================
DO $$ BEGIN
    CREATE TYPE document_status AS ENUM ('Pending', 'Processing', 'Completed', 'Failed', 'Deleted');
EXCEPTION WHEN duplicate_object THEN NULL;
END $$;

DO $$ BEGIN
    CREATE TYPE chat_role AS ENUM ('system', 'user', 'assistant');
EXCEPTION WHEN duplicate_object THEN NULL;
END $$;

DO $$ BEGIN
    CREATE TYPE processing_step_status AS ENUM ('Pending', 'Running', 'Succeeded', 'Failed', 'Skipped');
EXCEPTION WHEN duplicate_object THEN NULL;
END $$;

-- =========================================================
-- USERS / SECURITY BASE TABLES
-- =========================================================
CREATE TABLE IF NOT EXISTS app_users (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    username            CITEXT NOT NULL UNIQUE,
    display_name        TEXT NOT NULL,
    email               CITEXT UNIQUE,
    is_active           BOOLEAN NOT NULL DEFAULT TRUE,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS roles (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name                TEXT NOT NULL UNIQUE,
    description         TEXT,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS user_roles (
    user_id             UUID NOT NULL REFERENCES app_users(id) ON DELETE CASCADE,
    role_id             UUID NOT NULL REFERENCES roles(id) ON DELETE CASCADE,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id, role_id)
);

-- =========================================================
-- DOCUMENT MANAGEMENT
-- =========================================================
CREATE TABLE IF NOT EXISTS documents (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    owner_user_id        UUID REFERENCES app_users(id),
    file_name            TEXT NOT NULL,
    title                TEXT,
    content_type         TEXT NOT NULL DEFAULT 'application/pdf',
    file_size_bytes      BIGINT NOT NULL CHECK (file_size_bytes >= 0),
    storage_provider     TEXT NOT NULL DEFAULT 'local',
    storage_path         TEXT NOT NULL,
    checksum_sha256      TEXT,
    status               document_status NOT NULL DEFAULT 'Pending',
    total_pages          INTEGER NOT NULL DEFAULT 0 CHECK (total_pages >= 0),
    total_chunks         INTEGER NOT NULL DEFAULT 0 CHECK (total_chunks >= 0),
    language_code        TEXT,
    error_message        TEXT,
    uploaded_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
    processing_started_at TIMESTAMPTZ,
    processed_at         TIMESTAMPTZ,
    deleted_at           TIMESTAMPTZ,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_documents_status ON documents(status);
CREATE INDEX IF NOT EXISTS ix_documents_owner ON documents(owner_user_id);
CREATE INDEX IF NOT EXISTS ix_documents_uploaded_at ON documents(uploaded_at DESC);
CREATE INDEX IF NOT EXISTS ix_documents_file_name_trgm_placeholder ON documents USING btree (lower(file_name));

CREATE TABLE IF NOT EXISTS document_tags (
    document_id          UUID NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    tag                  TEXT NOT NULL,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (document_id, tag)
);

CREATE INDEX IF NOT EXISTS ix_document_tags_tag ON document_tags(tag);

CREATE TABLE IF NOT EXISTS document_processing_steps (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    document_id          UUID NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    step_name            TEXT NOT NULL,
    status               processing_step_status NOT NULL DEFAULT 'Pending',
    attempt_no           INTEGER NOT NULL DEFAULT 1 CHECK (attempt_no >= 1),
    started_at           TIMESTAMPTZ,
    completed_at         TIMESTAMPTZ,
    error_message        TEXT,
    metadata             JSONB NOT NULL DEFAULT '{}'::jsonb,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_processing_steps_document ON document_processing_steps(document_id, created_at);
CREATE INDEX IF NOT EXISTS ix_processing_steps_status ON document_processing_steps(status);

-- =========================================================
-- DOCUMENT CHUNKS + VECTOR EMBEDDINGS
-- Embedding model: text-embedding-3-small = 1536 dimensions
-- If model is changed, create a new embedding column/table with matching dimensions.
-- =========================================================
CREATE TABLE IF NOT EXISTS document_chunks (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    document_id          UUID NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    page_number          INTEGER NOT NULL CHECK (page_number >= 1),
    chunk_index          INTEGER NOT NULL CHECK (chunk_index >= 0),
    content              TEXT NOT NULL,
    content_hash         TEXT,
    token_count          INTEGER NOT NULL DEFAULT 0 CHECK (token_count >= 0),
    embedding_model      TEXT NOT NULL DEFAULT 'text-embedding-3-small',
    embedding            VECTOR(1536) NOT NULL,
    metadata             JSONB NOT NULL DEFAULT '{}'::jsonb,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_document_chunk UNIQUE (document_id, chunk_index)
);

CREATE INDEX IF NOT EXISTS ix_chunks_document_page ON document_chunks(document_id, page_number, chunk_index);
CREATE INDEX IF NOT EXISTS ix_chunks_document ON document_chunks(document_id);
CREATE INDEX IF NOT EXISTS ix_chunks_content_fts ON document_chunks USING gin (to_tsvector('simple', content));

-- HNSW vector index for cosine similarity.
-- Query example: ORDER BY embedding <=> :query_embedding LIMIT 5
CREATE INDEX IF NOT EXISTS ix_chunks_embedding_hnsw_cosine
ON document_chunks
USING hnsw (embedding vector_cosine_ops)
WITH (m = 16, ef_construction = 64);

-- Optional IVFFLAT alternative for very large datasets. Create only after enough rows exist.
-- CREATE INDEX ix_chunks_embedding_ivfflat_cosine
-- ON document_chunks
-- USING ivfflat (embedding vector_cosine_ops)
-- WITH (lists = 100);

-- =========================================================
-- CHAT SESSIONS / MESSAGES / CITATIONS
-- =========================================================
CREATE TABLE IF NOT EXISTS chat_sessions (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    document_id          UUID NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    owner_user_id        UUID REFERENCES app_users(id),
    title                TEXT NOT NULL DEFAULT 'New Chat',
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at           TIMESTAMPTZ NOT NULL DEFAULT now(),
    deleted_at           TIMESTAMPTZ
);

CREATE INDEX IF NOT EXISTS ix_chat_sessions_document ON chat_sessions(document_id);
CREATE INDEX IF NOT EXISTS ix_chat_sessions_owner ON chat_sessions(owner_user_id);
CREATE INDEX IF NOT EXISTS ix_chat_sessions_created_at ON chat_sessions(created_at DESC);

CREATE TABLE IF NOT EXISTS chat_messages (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    session_id           UUID NOT NULL REFERENCES chat_sessions(id) ON DELETE CASCADE,
    role                 chat_role NOT NULL,
    content              TEXT NOT NULL,
    prompt_tokens        INTEGER NOT NULL DEFAULT 0 CHECK (prompt_tokens >= 0),
    completion_tokens    INTEGER NOT NULL DEFAULT 0 CHECK (completion_tokens >= 0),
    total_tokens         INTEGER NOT NULL DEFAULT 0 CHECK (total_tokens >= 0),
    model_name           TEXT,
    response_time_ms     INTEGER CHECK (response_time_ms IS NULL OR response_time_ms >= 0),
    metadata             JSONB NOT NULL DEFAULT '{}'::jsonb,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_chat_messages_session_created ON chat_messages(session_id, created_at);
CREATE INDEX IF NOT EXISTS ix_chat_messages_role ON chat_messages(role);

CREATE TABLE IF NOT EXISTS chat_message_citations (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    message_id           UUID NOT NULL REFERENCES chat_messages(id) ON DELETE CASCADE,
    document_id          UUID NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    chunk_id             UUID NOT NULL REFERENCES document_chunks(id) ON DELETE CASCADE,
    page_number          INTEGER NOT NULL CHECK (page_number >= 1),
    content_preview      TEXT NOT NULL,
    similarity_score     REAL,
    rank_no              INTEGER NOT NULL CHECK (rank_no >= 1),
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_citations_message ON chat_message_citations(message_id, rank_no);
CREATE INDEX IF NOT EXISTS ix_citations_chunk ON chat_message_citations(chunk_id);

-- =========================================================
-- USAGE / COST / AUDIT
-- =========================================================
CREATE TABLE IF NOT EXISTS ai_usage_logs (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id              UUID REFERENCES app_users(id),
    document_id          UUID REFERENCES documents(id) ON DELETE SET NULL,
    session_id           UUID REFERENCES chat_sessions(id) ON DELETE SET NULL,
    operation            TEXT NOT NULL, -- embedding, chat_completion, rerank
    provider             TEXT NOT NULL DEFAULT 'OpenAI',
    model_name           TEXT NOT NULL,
    prompt_tokens        INTEGER NOT NULL DEFAULT 0,
    completion_tokens    INTEGER NOT NULL DEFAULT 0,
    total_tokens         INTEGER NOT NULL DEFAULT 0,
    estimated_cost_usd   NUMERIC(12, 6) NOT NULL DEFAULT 0,
    response_time_ms     INTEGER,
    success              BOOLEAN NOT NULL DEFAULT TRUE,
    error_message        TEXT,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_ai_usage_created_at ON ai_usage_logs(created_at DESC);
CREATE INDEX IF NOT EXISTS ix_ai_usage_user ON ai_usage_logs(user_id);
CREATE INDEX IF NOT EXISTS ix_ai_usage_document ON ai_usage_logs(document_id);

CREATE TABLE IF NOT EXISTS audit_logs (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    actor_user_id        UUID REFERENCES app_users(id),
    action               TEXT NOT NULL,
    entity_type          TEXT NOT NULL,
    entity_id            UUID,
    ip_address           INET,
    user_agent           TEXT,
    before_data          JSONB,
    after_data           JSONB,
    correlation_id       TEXT,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_audit_actor ON audit_logs(actor_user_id);
CREATE INDEX IF NOT EXISTS ix_audit_entity ON audit_logs(entity_type, entity_id);
CREATE INDEX IF NOT EXISTS ix_audit_created_at ON audit_logs(created_at DESC);
CREATE INDEX IF NOT EXISTS ix_audit_action ON audit_logs(action);

-- =========================================================
-- OUTBOX FOR BACKGROUND PROCESSING
-- Worker polls Pending messages every 5 seconds and transitions
-- Pending -> Processing -> Completed / Failed.
-- =========================================================
CREATE TABLE IF NOT EXISTS outbox_messages (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    type                 TEXT NOT NULL,
    payload              JSONB NOT NULL,
    status               TEXT NOT NULL DEFAULT 'Pending' CHECK (status IN ('Pending', 'Processing', 'Completed', 'Failed')),
    retry_count          INTEGER NOT NULL DEFAULT 0,
    available_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
    processing_started_at TIMESTAMPTZ,
    processed_at         TIMESTAMPTZ,
    locked_by            TEXT,
    locked_at            TIMESTAMPTZ,
    error_message        TEXT,
    created_at           TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_outbox_pending ON outbox_messages(status, available_at) WHERE status = 'Pending';
CREATE INDEX IF NOT EXISTS ix_outbox_processing ON outbox_messages(status, locked_at) WHERE status = 'Processing';

-- =========================================================
-- UPDATED_AT TRIGGER
-- =========================================================
CREATE OR REPLACE FUNCTION set_updated_at()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = now();
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_app_users_updated_at ON app_users;
CREATE TRIGGER trg_app_users_updated_at
BEFORE UPDATE ON app_users
FOR EACH ROW EXECUTE FUNCTION set_updated_at();

DROP TRIGGER IF EXISTS trg_documents_updated_at ON documents;
CREATE TRIGGER trg_documents_updated_at
BEFORE UPDATE ON documents
FOR EACH ROW EXECUTE FUNCTION set_updated_at();

DROP TRIGGER IF EXISTS trg_document_chunks_updated_at ON document_chunks;
CREATE TRIGGER trg_document_chunks_updated_at
BEFORE UPDATE ON document_chunks
FOR EACH ROW EXECUTE FUNCTION set_updated_at();

DROP TRIGGER IF EXISTS trg_chat_sessions_updated_at ON chat_sessions;
CREATE TRIGGER trg_chat_sessions_updated_at
BEFORE UPDATE ON chat_sessions
FOR EACH ROW EXECUTE FUNCTION set_updated_at();

-- =========================================================
-- SEARCH HELPER FUNCTION
-- =========================================================
CREATE OR REPLACE FUNCTION search_document_chunks(
    p_document_id UUID,
    p_query_embedding VECTOR(1536),
    p_top_k INTEGER DEFAULT 5,
    p_min_similarity REAL DEFAULT 0.0
)
RETURNS TABLE (
    chunk_id UUID,
    document_id UUID,
    page_number INTEGER,
    chunk_index INTEGER,
    content TEXT,
    similarity_score REAL
)
LANGUAGE sql
STABLE
AS $$
    SELECT
        dc.id AS chunk_id,
        dc.document_id,
        dc.page_number,
        dc.chunk_index,
        dc.content,
        (1 - (dc.embedding <=> p_query_embedding))::REAL AS similarity_score
    FROM document_chunks dc
    WHERE dc.document_id = p_document_id
      AND (1 - (dc.embedding <=> p_query_embedding)) >= p_min_similarity
    ORDER BY dc.embedding <=> p_query_embedding
    LIMIT p_top_k;
$$;

-- =========================================================
-- SEED ROLES
-- =========================================================
INSERT INTO roles (name, description)
VALUES
    ('Admin', 'System administrator'),
    ('User', 'Standard business user'),
    ('Auditor', 'Read-only audit user')
ON CONFLICT (name) DO NOTHING;

COMMIT;

-- =========================================================
-- SAMPLE VECTOR SEARCH QUERY
-- =========================================================
-- SELECT id, page_number, content, 1 - (embedding <=> $1::vector) AS similarity_score
-- FROM document_chunks
-- WHERE document_id = $2
-- ORDER BY embedding <=> $1::vector
-- LIMIT 5;
