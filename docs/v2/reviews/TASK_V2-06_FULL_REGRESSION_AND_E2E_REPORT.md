# TASK V2-06 — Full Regression and E2E Report

| Suite | Scope | Exact Result | Duration | Notes |
| :--- | :--- | :--- | :---: | :--- |
| **Backend (`dotnet test`)** | All unit, integration, security, adversarial, concurrency, storage & latency tests | **761 / 761 Passed** (`0` failed, `0` skipped) | `4 m 21 s` | Includes `V2MultiEntityAndSyntheticUsersTests` & `4` tests in `V2_06_AdversarialSecurityAndConcurrencyTests.cs` (`task-28558`) |
| **Frontend Build (`npm run build`)** | TypeScript + Vite production bundle | **Passed** (`0` TS errors) | `3.40s` | Verified in `task-28550` |
| **Frontend Lint (`npm run lint`)** | `oxlint` across `frontend/src` | **Passed** (`0` errors, warnings pre-existing) | `<1s` | Verified in `task-28550` |
| **Frontend Vitest (`npx vitest run`)** | All `15` test files | **86 / 86 Passed** (`0` failed) | `26.95s` | Verified in `task-28550` |
| **Playwright Non-AI (`01`–`08`, `10`–`14`)** | Unified non-AI E2E suite (legacy + V2-05/05A/05B + V2-06 responsive/a11y/service entities) | **22 / 22 Passed** (`0` failed, `0` skipped) | `4.8m` | Executed in `task-28578` against isolated JSON store (`JsonStorage__StorageRootPath` = `ZU_JSON_STORAGE_ROOT`) |
| **Playwright AI Spec (`09`)** | `09-ai-multi-agent-e2e.spec.ts` | **0 / 3 Passed** (Externally blocked) | `~2.9m` | Offline Ollama/Python AI runtime (`task-28320`); separate AI task `V2-07` |
