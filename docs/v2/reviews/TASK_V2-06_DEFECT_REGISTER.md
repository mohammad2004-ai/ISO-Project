# TASK V2-06 — Defect Register

| Defect ID | Category | Severity | Description & Reproduction | Root Cause & Fix | Verification | Status |
| :--- | :--- | :-: | :--- | :--- | :--- | :--- |
| **DEF-V206-001** | Frontend Responsive Layout | **Medium** | Mobile viewport (`390x844`) on `QmCommandCenter` exhibited `105px` horizontal overflow (`scrollWidth - clientWidth = 105`). | `App.tsx` top `<header>` flex container lacked `flex-wrap` and root wrapper lacked `overflow-x-hidden`. Added `overflow-x-hidden` on root container and `flex-wrap gap-3` on header (`App.tsx` L570-588). | `14-v2-06-responsive-a11y-and-service-entities.spec.ts` passed (`<= 2px` overflow on both `768px` & `390px`); `npm run build` & `86/86` Vitest passed. | **Closed** |
| **DEF-V206-002** | External AI Runtime | **Info (External)** | `09-ai-multi-agent-e2e.spec.ts` (`3` tests) fails when Ollama / Python AI service is offline. | External optional AI runtime not started in local non-AI environment; AI enhancement is scoped to `TASK V2-07`. | Documented separately in `TASK_V2-06_EXTERNAL_DEPENDENCY_INTEGRATION_REPORT.md`; non-AI app works cleanly (`22/22` E2E pass). | **External / Deferred to V2-07** |

Zero **Critical** or **High** application defects remain.
