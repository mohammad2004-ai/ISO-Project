# Release Final Preflight — Production Publish Content Audit

**Project File Modified:** `backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj`  
**Audit Method:** Clean non-incremental `.NET 10.0.402` Release build + `dotnet publish -c Release` executed directly from isolated `git archive` source extract (`CODE_CONFIG_DB_TEST_TREE_SHA=87493fba7712466e9dbf2dd3cc864de10ac0a896`).

---

## 1. Root Cause & Fix Applied in `ZU.IsoSystem.Api.csproj`

Prior to this preflight, the default ASP.NET Core Web SDK `Content` glob included `appsettings.Development.json` in `dotnet publish` outputs (`26` published files), requiring manual post-publish removal.

Added explicit MSBuild metadata in `backend/ZU.IsoSystem.Api/ZU.IsoSystem.Api.csproj`:

```xml
  <ItemGroup>
    <Content Update="appsettings.Development.json">
      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
      <CopyToPublishDirectory>Never</CopyToPublishDirectory>
    </Content>
  </ItemGroup>
```

---

## 2. Verified Publish vs. Build Behavior

| Verification Check | Observed Result |
|---|---|
| `appsettings.json` in `publish_api/` | **`True`** (`1,314` bytes — safe placeholder defaults, AI `Enabled: false`) |
| `appsettings.Production.json` in `publish_api/` | **`True`** (`397` bytes — strict Prod HTTP/CORS/HTTPS baseline) |
| `appsettings.Development.json` in `publish_api/` | **`False` (EXCLUDED)** (`25` total published files) |
| `appsettings.Development.json` in `bin/Release/net10.0/` | **`True`** (`Development`, `dotnet run`, and offline tests continue working unmodified) |
| Build warnings / errors on `ZU.IsoSystem.Api.csproj` | `0 Warning(s), 0 Error(s)` |
| Live secrets / keys / credentials in `publish_api/` | `0` real secrets (`appsettings.json:10` holds `Password=YOUR_DATABASE_PASSWORD`) |

---

## 3. Complete `25`-File Production Publish Inventory & SHA-256 Checksums

| # | Relative Path | Bytes | SHA-256 (lowercase hex) |
|---:|---|---:|---|
| 1 | `appsettings.json` | 1,314 | `a98a3aef9fe1b1af9a363da0ad43a24fa4c1cb6679e8d5681d71b08f586769d4` |
| 2 | `appsettings.Production.json` | 397 | `f4f915bf0592fde1b3db4b2c7f862bd083e851fecd508fb1665938b4fee2860a` |
| 3 | `Microsoft.AspNetCore.Authentication.JwtBearer.dll` | 52,008 | `e14533ff151d1857910892613933b2429656d21ec29af338e09301a5a261efa` |
| 4 | `Microsoft.AspNetCore.OpenApi.dll` | 193,320 | `ed704f63de95981f91ded8d0cc7642ad73c455b54e741b18dd42e9e44e60c51f` |
| 5 | `Microsoft.Bcl.Cryptography.dll` | 19,248 | `91c6bab93638c268569a38bc87770a5e3ef9932676f5b7a6d47aef4208062925` |
| 6 | `Microsoft.EntityFrameworkCore.Abstractions.dll` | 34,848 | `84b1761d9958c208b48c0b028c54eddb4f17803039eb420c642cc71442e66a09` |
| 7 | `Microsoft.EntityFrameworkCore.dll` | 2,825,760 | `f90d2aac4e9923fdeb518d70d8143b3a45f5d44bc9b6f2efeb06f98376bc715f` |
| 8 | `Microsoft.EntityFrameworkCore.Relational.dll` | 2,193,952 | `187eaad6b4ed168a3217677b8e9d325b7aeb94acf3a713f4d9556fa0057a526a` |
| 9 | `Microsoft.IdentityModel.Abstractions.dll` | 19,256 | `84a6c307fe84453c9fc3a1af45bf2302b5d2aba4d5b9bfb7d581d6a28787461f` |
| 10 | `Microsoft.IdentityModel.JsonWebTokens.dll` | 172,344 | `4f61fd3d3f5003951a09cdd27ffdc3c4841a158d27a6d7247be3e5939e7dab32` |
| 11 | `Microsoft.IdentityModel.Logging.dll` | 38,200 | `2bc4582ae62236f066901a7dcb2a88d04a181ad1978f2db2f4314df6ae1a50c6` |
| 12 | `Microsoft.IdentityModel.Protocols.dll` | 54,112 | `40ada0b98384788970117cadf63863edd99bd5bd6fb8076f6da68d65f6dbda4f` |
| 13 | `Microsoft.IdentityModel.Protocols.OpenIdConnect.dll` | 137,016 | `7921aef6fa1da2e563a237dda129b12407ac6c56448bb0eb7eebc59bb6c6babb` |
| 14 | `Microsoft.IdentityModel.Tokens.dll` | 407,392 | `106db045348a9b767f3002d4ec3bb582c9141f6d8e9966e1e0ad58a71ba42b8b` |
| 15 | `Microsoft.OpenApi.dll` | 591,712 | `dae97412c5804da0906639014cb6bd73b2cf37ad02da95437ded59578946e6e9` |
| 16 | `Npgsql.dll` | 1,478,656 | `e2bcafe1660fe4543fe9dfcabed972ec8d32259e5ea8009462ce1de23c7034c2` |
| 17 | `Npgsql.EntityFrameworkCore.PostgreSQL.dll` | 679,424 | `94fcf66e8e953fdb02c40c72ca89821dd5eed5324d4c0f12a7219ea8cd3d5a5e` |
| 18 | `System.IdentityModel.Tokens.Jwt.dll` | 91,960 | `3d55b14eabadaf18aefea2c4eb085428e0485063ae3ea91cac072e3b5f951a83` |
| 19 | `web.config` | 502 | `58991938f9a8c347ea0c8210a8b94f2e0673f18a8bfa886e7ddc839748b266ff` |
| 20 | `ZU.IsoSystem.Api.deps.json` | 11,925 | `0fdb0b43e2e2091a1dd0677d01be967af7c02f22a3cee650209298f69611fe35` |
| 21 | `ZU.IsoSystem.Api.dll` | 1,365,504 | `a88e067d55de8fa608024efce90947886bcc6eb77d69471c30fb7c167b222a75` |
| 22 | `ZU.IsoSystem.Api.exe` | 162,304 | `b2f944fef709081e09b44b2ae41affc9923b84f0d09bca439534d58365b48c38` |
| 23 | `ZU.IsoSystem.Api.pdb` | 289,036 | `63a2d4a5a1f9c0a9d6c39cc80dd0512348f26f951504ab9dcb40606a73734d9e` |
| 24 | `ZU.IsoSystem.Api.runtimeconfig.json` | 560 | `94b92d437d5be753ff0ba94af9064dbd50f8bf1a7459debbedf6cb5699910d50` |
| 25 | `ZU.IsoSystem.Api.staticwebassets.endpoints.json` | 53 | `c1686417e8d5c31bba969f12b6f3d2b35e6609adb5ca42f212261a3a02771aac` |

*(Dev/test artifacts excluded cleanly: `appsettings.Development.json`, `scripts/`, `*.Tests/`, `e2e/`, `database/scripts/adversarial/`, `ZU.IsoSystem.Api.http`.)*
