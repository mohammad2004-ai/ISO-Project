-- =============================================================================
-- ZU-ISO-System — Production Baseline Runtime Grants (Pre-Migration)
-- Target Database: zu_iso_db ONLY (PostgreSQL 18+)
-- Execution Role: postgres / DBA owner
-- =============================================================================

DO $$
BEGIN
    IF current_database() IS DISTINCT FROM 'zu_iso_db' THEN
        RAISE EXCEPTION 'PRODUCTION_GRANTS_ABORT: Expected database "zu_iso_db", got "%".', current_database();
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user') THEN
        RAISE EXCEPTION 'PRODUCTION_GRANTS_ABORT: Required runtime role "zu_iso_user" is missing.';
    END IF;

    IF pg_has_role('zu_iso_user', 'zu_iso_scanner_service', 'MEMBER')
       OR pg_has_role('zu_iso_user', 'zu_iso_scanner_service', 'USAGE')
       OR pg_has_role('zu_iso_user', 'zu_iso_scanner_service', 'SET') THEN
        RAISE EXCEPTION 'PRODUCTION_GRANTS_ABORT: Security boundary violation — "zu_iso_user" must NEVER overlap "zu_iso_scanner_service".';
    END IF;
END $$;

GRANT USAGE ON SCHEMA public TO zu_iso_user;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO zu_iso_user;
GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA public TO zu_iso_user;

