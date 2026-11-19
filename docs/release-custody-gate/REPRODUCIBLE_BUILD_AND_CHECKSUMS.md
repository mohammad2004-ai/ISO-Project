# Release Custody Gate — Reproducible Builds & Cryptographic Checksums

**Build Date:** `2026-11-14`  
**Build Source:** Isolated `git archive` extract (`CODE_CONFIG_DB_TEST_TREE_SHA=b7b68862553f5f4def2b670745effc7595f8d183`, `FULL_CURATED_PRE_CUSTODY_TREE_SHA=25be7fc006ec1583b1856ff6470e1fab3ca68ed5`) + frontend Vite production bundle (`frontend/dist/`).

---

## 1. Required SDK & Runtime Toolchain Versions

| Component | Exact Observed Version | Purpose |
|---|---|---|
| **.NET SDK** | `10.0.402` | Compiles & publishes `ZU.IsoSystem.Api.csproj` (`net10.0`) |
| **ASP.NET Core Runtime** | `Microsoft.AspNetCore.App 10.0.13` (`Microsoft.NETCore.App 10.0.13` / `10.0.11`) | Target runtime for production API host |
| **Node.js Runtime** | `v24.19.0` | Executes Vite / TypeScript frontend toolchain (`npm 11.17.0`) |
| **PostgreSQL Server** | `18.x` (verified on `18.6`) | Target database server enforced by `database/production/01_PRODUCTION_BASE_SCHEMA_DDL.sql` |

---

## 2. Deterministic Source Tree SHAs

Because Git tree SHAs hash exact file paths and blobs inside each tree:
- **`CODE_CONFIG_DB_TEST_TREE_SHA` (`212` files — `.gitignore`, `README.md`, `backend/`, `frontend/`, `database/`, `e2e/`, `scripts/` excluding `docs/`):**  
  `b7b68862553f5f4def2b670745effc7595f8d183` *(reproduces identically regardless of Markdown release report edits under `docs/`)*.
- **`FULL_CURATED_PRE_CUSTODY_TREE_SHA` (`391` files — includes existing `docs/`, prior to adding `docs/release-custody-gate/`):**  
  `25be7fc006ec1583b1856ff6470e1fab3ca68ed5`.
- Final commit tree SHA covering all `398` files (`212` + `179` prior docs + `7` custody-gate reports) is computed at the moment the release custodian stages the `docs/release-custody-gate/` directory (`git write-tree`).

---

## 3. Reproducible Build Outputs Executed

1. **Backend `.NET` Release Build (on extracted archive):**
   `dotnet build backend\ZU.IsoSystem.Api\ZU.IsoSystem.Api.csproj -c Release --nologo -v minimal` -> **`0 Warning(s), 0 Error(s)` (`7.26s`)**
2. **Backend `.NET` Release Publish (on extracted archive):**
   `dotnet publish backend\ZU.IsoSystem.Api\ZU.IsoSystem.Api.csproj -c Release -o <publish_dir> --nologo --no-build` -> **`26` published runtime files**, zero tests, zero `scripts/` SQL fixtures.
3. **Frontend TypeScript + Vite Production Build:**
   `npm --prefix frontend run build` (`tsc -b && vite build`, `vite v8.3.5`) -> **`2052` modules transformed (`649ms`), `4` output files** under `frontend/dist/`.

---

## 4. Exact File Sizes & SHA-256 Checksums

### 4.1 `.NET` Published Backend API (`publish_api/` — `26` files)

| File | Bytes | SHA-256 (lowercase hex) |
|---|---:|---|
| `ZU.IsoSystem.Api.dll` | 1,363,968 | `013fa90c9911a294f409f3833d495156ac854dc9660880dc87d5307253107196` |
| `ZU.IsoSystem.Api.exe` | 162,304 | `b2f944fef709081e09b44b2ae41affc9923b84f0d09bca439534d58365b48c38` |
| `ZU.IsoSystem.Api.pdb` | 288,852 | `04598c9b08f72685c01d16fe8d0fc297e40dd4cec7c6203ded7ed403d732903c` |
| `ZU.IsoSystem.Api.deps.json` | 11,925 | `0fdb0b43e2e2091a1dd0677d01be967af7c02f22a3cee650209298f69611fe35` |
| `ZU.IsoSystem.Api.runtimeconfig.json` | 560 | `94b92d437d5be753ff0ba94af9064dbd50f8bf1a7459debbedf6cb5699910d50` |
| `ZU.IsoSystem.Api.staticwebassets.endpoints.json` | 53 | `c1686417e8d5c31bba969f12b6f3d2b35e6609adb5ca42f212261a3a02771aac` |
| `appsettings.json` | 1,314 | `a98a3aef9fe1b1af9a363da0ad43a24fa4c1cb6679e8d5681d71b08f586769d4` |
| `appsettings.Development.json` | 589 | `28ad581a445101c7132217ed4226121e9a2293e28f20b1c942df1f27bb4ec3e2` |
| `appsettings.Production.json` | 397 | `f4f915bf0592fde1b3db4b2c7f862bd083e851fecd508fb1665938b4fee2860a` |
| `web.config` | 502 | `58991938f9a8c347ea0c8210a8b94f2e0673f18a8bfa886e7ddc839748b266ff` |
| `Microsoft.AspNetCore.Authentication.JwtBearer.dll` | 52,008 | `e14533ff151d1857910892613933b2429656d21ec29af338e09301a5a261efa` |
| `Microsoft.AspNetCore.OpenApi.dll` | 193,320 | `ed704f63de95981f91ded8d0cc7642ad73c455b54e741b18dd42e9e44e60c51f` |
| `Microsoft.Bcl.Cryptography.dll` | 19,248 | `91c6bab93638c268569a38bc87770a5e3ef9932676f5b7a6d47aef4208062925` |
| `Microsoft.EntityFrameworkCore.Abstractions.dll` | 34,848 | `84b1761d9958c208b48c0b028c54eddb4f17803039eb420c642cc71442e66a09` |
| `Microsoft.EntityFrameworkCore.dll` | 2,825,760 | `f90d2aac4e9923fdeb518d70d8143b3a45f5d44bc9b6f2efeb06f98376bc715f` |
| `Microsoft.EntityFrameworkCore.Relational.dll` | 2,193,952 | `187eaad6b4ed168a3217677b8e9d325b7aeb94acf3a713f4d9556fa0057a526a` |
| `Microsoft.IdentityModel.Abstractions.dll` | 19,256 | `84a6c307fe84453c9fc3a1af45bf2302b5d2aba4d5b9bfb7d581d6a28787461f` |
| `Microsoft.IdentityModel.JsonWebTokens.dll` | 172,344 | `4f61fd3d3f5003951a09cdd27ffdc3c4841a158d27a6d7247be3e5939e7dab32` |
| `Microsoft.IdentityModel.Logging.dll` | 38,200 | `2bc4582ae62236f066901a7dcb2a88d04a181ad1978f2db2f4314df6ae1a50c6` |
| `Microsoft.IdentityModel.Protocols.dll` | 54,112 | `40ada0b98384788970117cadf63863edd99bd5bd6fb8076f6da68d65f6dbda4f` |
| `Microsoft.IdentityModel.Protocols.OpenIdConnect.dll` | 137,016 | `7921aef6fa1da2e563a237dda129b12407ac6c56448bb0eb7eebc59bb6c6babb` |
| `Microsoft.IdentityModel.Tokens.dll` | 407,392 | `106db045348a9b767f3002d4ec3bb582c9141f6d8e9966e1e0ad58a71ba42b8b` |
| `Microsoft.OpenApi.dll` | 591,712 | `dae97412c5804da0906639014cb6bd73b2cf37ad02da95437ded59578946e6e9` |
| `Npgsql.dll` | 1,478,656 | `e2bcafe1660fe4543fe9dfcabed972ec8d32259e5ea8009462ce1de23c7034c2` |
| `Npgsql.EntityFrameworkCore.PostgreSQL.dll` | 679,424 | `94fcf66e8e953fdb02c40c72ca89821dd5eed5324d4c0f12a7219ea8cd3d5a5e` |
| `System.IdentityModel.Tokens.Jwt.dll` | 91,960 | `3d55b14eabadaf18aefea2c4eb085428e0485063ae3ea91cac072e3b5f951a83` |

### 4.2 Frontend Vite Production Bundle (`frontend/dist/` — `4` files)

| File | Bytes | SHA-256 (lowercase hex) |
|---|---:|---|
| `index.html` | 981 | `ce335a9062f635d7af1334b5acfb5f5f1746ff2a5732b836b25560794296a1fa` |
| `assets/index-C9EBPxUK.js` | 655,266 | `1066daca125f0ceb0244cda987952a0eaa881b765da52157d3cd2642dbfea0e9` |
| `assets/index-DUOf0c4F.css` | 64,778 | `94bece7338b728e7e61f22284d2d1db866eb34c91eb070664eddf9a0ea15edc3` |
| `favicon.svg` | 9,522 | `61bc9a161de58248288e6905425d7180f0624c2865007b97d763fdac12043a66` |

