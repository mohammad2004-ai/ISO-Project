-- =============================================================================
-- ZU-ISO-SYSTEM — V14.1 CLUSTER-LEVEL ROLE PROVISIONING (DBA-ONLY)
-- Scope: PostgreSQL Cluster-Global Role ONLY (NOT part of database-local V14.1)
-- Authorization Warning (P0-1):
--   Roles in PostgreSQL are CLUSTER-WIDE objects shared across all databases in the
--   instance. Creating or altering roles requires explicit DBA / superuser or CREATEROLE
--   approval SEPARATE from per-database V14.1 migration execution.
-- Target Role: zu_iso_scanner_service (NOLOGIN capability role)
-- Next DBA Step (environment-specific, not executed here):
--   Bind an authenticated PostgreSQL scanner login identity via:
--     GRANT zu_iso_scanner_service TO <authenticated_scanner_login_role>;
--   and register its approved identity mapping in public.trusted_security_scanner_identities.
-- =============================================================================

DO $$
DECLARE
    v_can_provision BOOLEAN;
    v_role_rec RECORD;
BEGIN
    SELECT (rolsuper OR rolcreaterole)
    INTO v_can_provision
    FROM pg_roles
    WHERE rolname = current_user;

    IF v_can_provision IS NOT TRUE THEN
        RAISE EXCEPTION 'DBA_ROLE_PROVISION_DENIED: Current role "%" lacks SUPERUSER or CREATEROLE privilege.', current_user;
    END IF;

    SELECT rolname, rolcanlogin, rolsuper, rolcreatedb, rolcreaterole, rolbypassrls, rolinherit, rolreplication
    INTO v_role_rec
    FROM pg_roles
    WHERE rolname = 'zu_iso_scanner_service';

    IF NOT FOUND THEN
        CREATE ROLE zu_iso_scanner_service
            NOLOGIN
            NOSUPERUSER
            NOCREATEDB
            NOCREATEROLE
            NOINHERIT
            NOREPLICATION
            NOBYPASSRLS;

        RAISE NOTICE 'DBA_CLUSTER_ROLE_CREATED: Provisioned NOLOGIN capability role zu_iso_scanner_service.';
    ELSE
        IF v_role_rec.rolcanlogin IS NOT FALSE
           OR v_role_rec.rolsuper IS NOT FALSE
           OR v_role_rec.rolcreatedb IS NOT FALSE
           OR v_role_rec.rolcreaterole IS NOT FALSE
           OR v_role_rec.rolbypassrls IS NOT FALSE
           OR v_role_rec.rolinherit IS NOT FALSE
           OR v_role_rec.rolreplication IS NOT FALSE THEN
            RAISE EXCEPTION 'DBA_ROLE_MISCONFIGURED: Existing role zu_iso_scanner_service violates NOLOGIN least-privilege profile (canlogin=%, super=%, createdb=%, createrole=%, bypassrls=%, inherit=%, replication=%).',
                v_role_rec.rolcanlogin, v_role_rec.rolsuper, v_role_rec.rolcreatedb,
                v_role_rec.rolcreaterole, v_role_rec.rolbypassrls, v_role_rec.rolinherit, v_role_rec.rolreplication;
        END IF;

        RAISE NOTICE 'DBA_CLUSTER_ROLE_VERIFIED: Role zu_iso_scanner_service already exists with compliant NOLOGIN least-privilege profile.';
    END IF;

    -- Fail closed if any ordinary application role or PUBLIC has direct or transitive access
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_test_user')
       AND (
           pg_has_role('zu_iso_test_user', 'zu_iso_scanner_service', 'MEMBER')
           OR pg_has_role('zu_iso_test_user', 'zu_iso_scanner_service', 'USAGE')
           OR pg_has_role('zu_iso_test_user', 'zu_iso_scanner_service', 'SET')
           OR pg_has_role('zu_iso_scanner_service', 'zu_iso_test_user', 'MEMBER')
       ) THEN
        RAISE EXCEPTION 'DBA_ROLE_CROSSOVER: Role zu_iso_test_user must share zero transitive membership with zu_iso_scanner_service.';
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'zu_iso_user')
       AND (
           pg_has_role('zu_iso_user', 'zu_iso_scanner_service', 'MEMBER')
           OR pg_has_role('zu_iso_user', 'zu_iso_scanner_service', 'USAGE')
           OR pg_has_role('zu_iso_user', 'zu_iso_scanner_service', 'SET')
           OR pg_has_role('zu_iso_scanner_service', 'zu_iso_user', 'MEMBER')
       ) THEN
        RAISE EXCEPTION 'DBA_ROLE_CROSSOVER: Role zu_iso_user must share zero transitive membership with zu_iso_scanner_service.';
    END IF;

    IF EXISTS (
        SELECT 1
        FROM pg_auth_members am
        JOIN pg_roles sr ON sr.oid = am.roleid
        WHERE sr.rolname = 'zu_iso_scanner_service'
          AND am.member = 0
    ) THEN
        RAISE EXCEPTION 'DBA_ROLE_CROSSOVER: PUBLIC must never be granted membership in zu_iso_scanner_service.';
    END IF;
END $$;

