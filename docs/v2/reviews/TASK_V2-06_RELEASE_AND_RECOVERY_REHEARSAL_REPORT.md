# TASK V2-06 — Release and Recovery Rehearsal Report

**Target Commit:** `v2/planning` (`22261fce6994da5b4fa03ae9c89181cfe77394c7` + V2-06 test & mobile fix)  
**Production-Equivalent Build Commands:**
- Backend: `dotnet publish backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release -o <release_dir>`
- Frontend: `cd frontend && npm run build` (`895ms`, `0` TypeScript errors)

---

## 1. Rehearsal Execution (`task-28451`)

1. Published Release binary (`ZU.IsoSystem.Api.dll`) to isolated directory and booted against clean isolated storage (`JsonStorage__StorageRootPath`).
2. Verified `/api/v1/health` returned `Healthy`.
3. Logged in, queried `v2/overview` (`23` entities = `16` colleges + `7` admin/service), and created a new `Draft` audit in `FAC_ARTS` (`id=1e103806-2f46-493f-8621-b145c17baf58`).
4. Stopped the Release binary cleanly, backed up the full JSON storage root, and restored to a second clean isolated directory (`124ms` total copy/restore).
5. Booted the Release binary against the restored target: `/api/v1/health` = `Healthy`, `TotalSupportedEntities = 23` (`16` colleges, `7` admin/service), and `GET /api/v1/audits/1e103806-2f46-493f-8621-b145c17baf58` returned `UNIT=FAC_ARTS`, `STATUS=Draft` with zero data loss.

## 2. Production Guard Verification

- `ProductionEnvironment_BlocksSyntheticTestUserSeeding` verified `SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync` throws `SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION` when `IsProduction()` is true.
- Full release handover instructions remain documented in [V2_RELEASE_HANDOVER_PACKAGE.md](../V2_RELEASE_HANDOVER_PACKAGE.md).
