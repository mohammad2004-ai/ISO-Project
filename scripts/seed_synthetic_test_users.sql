-- ==============================================================================
-- ZU-ISO-System — Synthetic Test Users Seed Script
-- Idempotent insertion of synthetic test users for Quality Manager operational testing
-- Target: users table
-- Canonical Execution Order: Execute BEFORE scripts/add_employee_number_and_auth.sql
-- (also self-heals employee_number/password_hash if run after auth migration).
-- ==============================================================================

INSERT INTO users (id, username, email, full_name_ar, full_name_en, is_active, created_at_utc)
VALUES 
    (
        'd1111111-1111-1111-1111-111111111111',
        'samer.khaled',
        'samer.khaled@zu.edu.jo',
        'سامر خالد',
        'Samer Khaled',
        TRUE,
        clock_timestamp()
    ),
    (
        'd2222222-2222-2222-2222-222222222222',
        'layan.ahmad',
        'layan.ahmad@zu.edu.jo',
        'ليان أحمد',
        'Layan Ahmad',
        TRUE,
        clock_timestamp()
    ),
    (
        'd3333333-3333-3333-3333-333333333333',
        'omar.mahmoud',
        'omar.mahmoud@zu.edu.jo',
        'عمر محمود',
        'Omar Mahmoud',
        TRUE,
        clock_timestamp()
    )
ON CONFLICT (username) DO UPDATE SET
    full_name_ar = EXCLUDED.full_name_ar,
    full_name_en = EXCLUDED.full_name_en,
    email = EXCLUDED.email,
    is_active = EXCLUDED.is_active;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'users' AND column_name = 'employee_number'
    ) AND EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'users' AND column_name = 'password_hash'
    ) THEN
        EXECUTE $upd$
            UPDATE public.users AS u
            SET employee_number = COALESCE(u.employee_number, v.emp_no),
                password_hash = COALESCE(u.password_hash, v.pw_hash)
            FROM (VALUES
                ('samer.khaled', '48920', 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='),
                ('layan.ahmad', '44521', 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='),
                ('omar.mahmoud', '45632', 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew==')
            ) AS v(uname, emp_no, pw_hash)
            WHERE u.username = v.uname
              AND (u.employee_number IS NULL OR u.password_hash IS NULL);
        $upd$;
    END IF;
END $$;

