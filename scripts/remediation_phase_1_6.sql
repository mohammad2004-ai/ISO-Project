-- Phase 1.6: Idempotent Migration for Audit Status Constraint
-- Zarqa University ISO Quality Management System

DO $$
BEGIN
    -- 1. Check if the constraint already exists
    IF NOT EXISTS (
        SELECT 1 
        FROM pg_constraint 
        WHERE conname = 'chk_audits_status'
    ) THEN
        -- 2. Verify whether any existing rows violate the allowed statuses
        IF EXISTS (
            SELECT 1 FROM audits 
            WHERE current_status NOT IN (
                'Draft', 
                'Ready', 
                'EvidenceCollection', 
                'Assessment', 
                'QualityReview', 
                'CapPlanRequired', 
                'CorrectiveActions', 
                'ReadyForClosure', 
                'Closed'
            )
        ) THEN
            RAISE EXCEPTION 'Database contains unknown audit statuses. Migration halted without modifying data.';
        ELSE
            ALTER TABLE audits
            ADD CONSTRAINT chk_audits_status
            CHECK (current_status IN (
                'Draft', 
                'Ready', 
                'EvidenceCollection', 
                'Assessment', 
                'QualityReview', 
                'CapPlanRequired', 
                'CorrectiveActions', 
                'ReadyForClosure', 
                'Closed'
            ));
            RAISE NOTICE 'Constraint chk_audits_status successfully applied.';
        END IF;
    ELSE
        RAISE NOTICE 'Constraint chk_audits_status already exists. Skipping.';
    END IF;
END $$;

