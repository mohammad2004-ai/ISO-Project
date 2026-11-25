# TASK V2-06 — Full Regression and E2E Report

| Suite | Scope | Exact Result | Duration | Notes |
| :--- | :--- | :--- | :---: | :--- |
| **Backend (`dotnet test`)** | All unit, integration, security, adversarial, concurrency, storage & latency tests | **760 / 760 Passed** (`0` failed, `0` skipped) | `4 m 1 s` | Includes `3` new tests in `V2_06_AdversarialSecurityAndConcurrencyTests.cs` |
| **Frontend Build (`npm run build`)** | TypeScript + Vite production bundle | **Passed** (`0` TS errors) | `895ms` | Post `App.tsx` mobile fix |
| **Frontend Lint (`npm run lint`)** | `oxlint` across `frontend/src` | **Passed** (`0` errors, warnings pre-existing) | `<1s` | Post `App.tsx` mobile fix |
| **Frontend Vitest (`npx vitest run`)** | All `15` test files | **86 / 86 Passed** (`0` failed) | `11.54s` | Post `App.tsx` mobile fix |
| **Playwright Non-AI (`01`–`08`, `10`–`13`)** | All legacy & V2-05/05A/05B specs | **21 / 21 Passed** (`0` failed, `0` skipped) | `4.9m` | Executed in `task-28463` against isolated JSON store |
| **Playwright V2-06 (`14`)** | Tablet `768px`, Mobile `390px`, keyboard Tab/headings, all 7 admin/service reps (`9907`, `9924`–`9929`) | **1 / 1 Passed** (`0` failed) | `8.7s` | Executed in `task-28471` post `App.tsx` mobile fix (`22 / 22` total non-AI E2E pass) |
| **Playwright AI Spec (`09`)** | `09-ai-multi-agent-e2e.spec.ts` | **0 / 3 Passed** (Externally blocked) | `~2.9m` | Offline Ollama/Python AI runtime (`task-28320`); separate AI task `V2-07` |
