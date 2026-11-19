-- ==============================================================================
-- ZU-ISO-System — Stage 5: Employee Authentication Migration
-- Adds employee_number column and populates secure password_hash for test users
-- ==============================================================================

-- 1. Add employee_number column if not exists
ALTER TABLE users ADD COLUMN IF NOT EXISTS employee_number character varying(50);

-- 2. Create unique index on employee_number
CREATE UNIQUE INDEX IF NOT EXISTS uq_users_employee_number ON users(employee_number) WHERE employee_number IS NOT NULL;

-- 3. Populate employee_number and PBKDF2 password_hash for test users
-- Standard test password: ZuIso@2026!
UPDATE users 
SET 
    employee_number = '41082',
    password_hash = 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='
WHERE username = 'qm.dev';

UPDATE users 
SET 
    employee_number = '42015',
    password_hash = 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='
WHERE username = 'auditor.lead';

UPDATE users 
SET 
    employee_number = '43108',
    password_hash = 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='
WHERE username = 'qo.it';

UPDATE users 
SET 
    employee_number = '48920',
    password_hash = 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='
WHERE username = 'samer.khaled';

UPDATE users 
SET 
    employee_number = '44521',
    password_hash = 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='
WHERE username = 'layan.ahmad';

UPDATE users 
SET 
    employee_number = '45632',
    password_hash = 'AQAAAAIAAYagAAAAEHPtTWAT/kTWwaf37ZYNVPjYOQj+pdqq0789LTTJSBDwQbrMymaNZpd13mO/LGI+Ew=='
WHERE username = 'omar.mahmoud';

