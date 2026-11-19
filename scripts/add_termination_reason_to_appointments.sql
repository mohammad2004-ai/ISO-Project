-- Migration: Add termination_reason column to quality_officer_appointments
-- Target: zu_iso_test_db (DO NOT execute on zu_iso_db without explicit approval)

ALTER TABLE quality_officer_appointments 
ADD COLUMN IF NOT EXISTS termination_reason TEXT;

