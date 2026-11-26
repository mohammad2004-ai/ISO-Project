# TASK V2-06 — Release and Recovery Rehearsal Report

**Target Commit:** `v2/planning` (`cc50486160d714ab0548f5a3352d7ad5371fc517`, clean working tree `STATUS_COUNT=0`)  
**Production-Equivalent Build Commands:**
- Backend: `dotnet publish backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj -c Release -o <release_dir>`
- Frontend: `cd frontend && npm run build` (`3.40s`, `0` TypeScript errors)

---

## 1. Rehearsal Execution (`V2-06.1` Clean-Commit Rehearsal, `task-28614`)

1. Verified clean git working tree at `cc50486160d714ab0548f5a3352d7ad5371fc517` (`STATUS_COUNT=0`), published Release binary (`ZU.IsoSystem.Api.dll`) to isolated directory, and booted against clean isolated storage (`JsonStorage__StorageRootPath` = `ZU_JSON_STORAGE_ROOT`).
2. Verified `/api/v1/health` returned `Healthy` (`database: Connected`).
3. Logged in as `41082`, queried `v2/overview` (`23` entities, `189ms`), queried `v2/search?q=FAC_ARTS` (`2` results, `103ms`), and created a new `Draft` audit in `FAC_ARTS` (`id=10b84820-05d0-49f7-821a-bd368289e739`).
4. Stopped the Release binary cleanly, backed up the full JSON storage root, and restored to a second clean isolated directory (`117ms` total copy/restore).
5. Booted the Release binary against the restored target: `/api/v1/health` = `Healthy`, `totalSupportedEntities = 23`, and `GET /api/v1/audits/10b84820-05d0-49f7-821a-bd368289e739` returned `UNIT=FAC_ARTS` with zero data loss.

## 2. Production Guard Verification

- `ProductionEnvironment_BlocksSyntheticTestUserSeeding` verified `SyntheticV2TestUsers.SeedIntoIsolatedEnvironmentAsync` throws `SYNTHETIC_USERS_FORBIDDEN_IN_PRODUCTION` when `IsProduction()` is true.
- Full release handover instructions remain documented in [V2_RELEASE_HANDOVER_PACKAGE.md](../V2_RELEASE_HANDOVER_PACKAGE.md).
