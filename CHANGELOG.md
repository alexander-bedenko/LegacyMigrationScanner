# Changelog

All notable changes to this project are documented here. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
versioning: [SemVer](https://semver.org/).

## [Unreleased]

## [0.9.0] - 2026-12-29

### Changed
- LMS110 costs the same per file however often the file uses System.Web types (new `PerFile` scaling, also available in
  `--rules` overrides). `--deep` counts every use and therefore estimated the same code up to 44% higher than a normal
  scan; on real solutions the two modes now differ by about 5% at most. Reports still show the number of occurrences. If you
  calibrated `--hours-per-point` on `--deep` scans, run `lms calibrate` again.
- Updated Roslyn (Microsoft.CodeAnalysis.CSharp) to 5.13.0 and ModelContextProtocol to 2.5.0.

## [0.8.3] - 2026-12-22

Findings and estimates change for the same code. If you use `--baseline`, save a new one with this version: LMS005,
LMS306 and LMS602 can show up as new and trip `--fail-on-new`.

### Fixed
Found by scanning public .NET Framework solutions (eShopModernizing, BlogEngine.NET, nopCommerce 3.90):
- LMS400 no longer reports the `.edmx` that a WCF Data Services (OData) service reference saves: it is service
  metadata, not an Entity Framework model.
- LMS110 in syntax mode no longer counts `System.Web.IHtmlString`, which still exists on modern .NET.
- LMS300 reports a `MarshalByRefObject` base class only if the solution uses .NET Remoting or creates AppDomains, in
  any project. The class itself still exists on modern .NET.
- LMS306 also covers `WebConfigurationManager`.
- Web projects that host only `.svc` endpoints are classified as WCF services (LMS005 instead of LMS004). Visual Studio
  gives them the plain web application GUID.
- LMS500 ignores the standard Razor sections (`host`, `pages`), and LMS103 ignores handlers mapped to `System.Web` types
  such as `HttpForbiddenHandler`.
- `Microsoft.Bcl`, `Microsoft.Bcl.Build` and `Microsoft.Bcl.Async` are reported as not needed (LMS602) instead of
  unknown (LMS603).
- `--deep` ignores generated `*.designer.cs` files, which inflated LMS110/LMS310 and the estimate.
- `--deep` without `--target` no longer reports WinForms/WPF types as missing (LMS310). It warns that they were not
  checked and suggests `--target netX.0-windows`.
- LMS310 no longer reports types that Microsoft ships as packages, such as `System.DirectoryServices`,
  `System.Management`, `ServiceBase` and `EventLog`.

## [0.8.2] - 2026-12-21

### Fixed
- LMS210 looks across the whole project instead of one file. A `[ServiceContract]` counts as client-side when a
  `ClientBase<T>` / `DuplexClientBase<T>` anywhere in the project wraps it and no class in the project implements
  it. A contract that a service class implements now stays server-side even when a proxy for it exists.

## [0.8.1] - 2026-12-21

### Fixed
- `--deep` crashed with "Could not find a part of the path" when the reference assembly cache (`<cache>/refasm`) kept
  its `.complete` marker but lost its files, for example after a temp-folder cleanup. A cached package now counts only
  if its DLLs are present. Otherwise it is downloaded again. If the cache cannot be repaired, deep mode falls back with
  a warning. Affects .NET Framework reference assemblies (since 0.5.0) and `--target` targeting packs.

## [0.8.0] - 2026-12-21

### Added
- `--target <tfm>` for `--deep` (scan and `lms mcp`) checks .NET Framework types against a migration target
  (`net8.0`, `net8.0-windows`, ...) instead of the tool's runtime. The targeting packs (`Microsoft.NETCore.App.Ref`,
  plus `Microsoft.WindowsDesktop.App.Ref` for `-windows`) are downloaded once, at the latest stable patch, and cached.
  With `-windows`, WinForms/WPF types no longer count as missing (LMS310). If a pack is unavailable, the scan falls
  back to the tool runtime with a warning.
- Reports state the framework deep mode checked against (`deepTarget` in JSON; Markdown and HTML headers).

## [0.7.0] - 2026-12-21

### Added
- Private NuGet feeds: `--nuget-config <file>` (also for `lms mcp`) uses the file's `packageSources` and
  `packageSourceCredentials`. `ClearTextPassword` may reference `%ENV_VARS%`, and `NuGetPackageSourceCredentials_<name>`
  overrides it. Credentials are sent as Basic auth only to the feed's own host over https and never appear in logs or
  reports. A 401/403 now explains how to configure credentials instead of a bare status code (ADR 0006).

## [0.6.1] - 2026-12-20

### Fixed
- LMS210 no longer counts client-side WCF contracts as server contracts: a `[ServiceContract]` is skipped when a
  `ClientBase<T>` / `DuplexClientBase<T>` in the same file wraps it, when svcutil / dotnet-svcutil generated it
  (`[GeneratedCode]`), or when the file is under `Service References/` or `Connected Services/`. Client proxies stay
  reported as LMS211.
- LMS110 without `--deep`: `using System.Web;` is reported only when the file names a System.Web type that modern
  .NET lacks (`HttpContext`, `HttpCookie`, `HttpContextBase`, ...). Files that use only `HttpUtility`, or nothing from
  the namespace, are no longer flagged; `System.Web.HttpUtility` qualified or via `using static` is not flagged either.
  The type list comes from the .NET Framework 4.8 reference assemblies, and a test keeps it in sync.

## [0.6.0] - 2026-12-18

### Added
- Packages whose nuspec declares no target frameworks (common for old packages) are no longer reported as Unknown:
  the .nupkg (up to 64 MB) is downloaded and its `lib/<tfm>/` and `ref/<tfm>/` folders decide the status; assemblies
  directly in `lib/` count as .NET Framework. Content-, build- and tools-only packages stay Unknown with a clearer reason.

### Changed
- Portable class library profiles that include .NET Framework 4.5+ and a Windows 8 / Windows Phone 8.1 target
  (e.g. `portable-net45+win8+wpa81`) count as modern-compatible, matching NuGet's PCL-to-netstandard mapping.

## [0.5.1] - 2026-12-17

### Security
- Microsoft.Extensions.* 11.0.1: brings System.Text.Json 11.0.1 (GHSA-jhxf-6qff-p2jg, GHSA-mr7c-36pq-2g89 in 11.0.0).

### Changed
- License copyright holder and package authors use the full name (Alexander Bedenko); the license is unchanged (MIT).
- Releases publish to NuGet.org via Trusted Publishing (GitHub OIDC → 1-hour API key; no stored secret). The
  workflow can be re-run for an existing tag (`workflow_dispatch`), replacing that GitHub release's assets.
- Dependencies: ModelContextProtocol 2.4.1, Microsoft.NET.Test.Sdk 18.13.0, xunit.runner.visualstudio 4.0.2.

## [0.5.0] - 2026-11-24

### Added
- Deep mode `--deep` (scan and mcp, ADR 0005): compiles each .NET Framework project with Roslyn without MSBuild —
  Compile items, official .NET Framework reference assemblies (downloaded once from the NuGet feed into
  `<cache>/refasm`, DLLs only), existing HintPath DLLs and referenced projects — and checks every used Framework type
  against modern .NET. System.Web is reported by symbol (LMS110; `HttpUtility` alone no longer counts), other missing
  APIs without a dedicated rule as new **LMS310**. Vendored HintPath DLLs are inspected: **LMS607** (references
  Framework-only assemblies), **LMS608** (built for .NET Framework). Falls back to syntax analysis per project when
  reference assemblies are unavailable; unresolved HintPaths are reported as a warning. Reports show the mode.
- Fixture: `LegacyShop.Data/OrderNotifications.cs` (MSMQ + `HttpUtility`) showcasing deep vs syntax results.

## [0.4.0] - 2026-11-24

### Added
- `lms mcp`: Model Context Protocol server over stdio (ADR 0004) for Claude Code, Claude Desktop, VS Code and other
  MCP clients. Read-only tools `scan_solution`, `get_findings`, `explain_finding`, `get_packages` with structured
  output, and the `plan_migration` prompt for an LLM-written phased migration plan. Scan results are cached per
  session; tools only read inside allowed roots (working directory or `--root <dir>`); logs go to stderr.
- `LegacyMigrationScanner.Mcp` library (`IMcpServerBuilder.WithLegacyMigrationScanner()`) to host the tools elsewhere.

## [0.3.0] - 2026-11-24

### Added
- `--baseline <report.json>`: diff against a previous JSON report by finding fingerprint (`lmsFindingHash/v1`,
  ignores line numbers and counts). Console summary and Markdown report show new / fixed / unchanged findings,
  SARIF results get `baselineState`, the JSON report a `baseline` object. 0.2.0 reports are fingerprinted on load.
- `--fail-on-new`: exit code 2 when the scan has findings not in the baseline; with `--fail-on`, only new findings
  at or above that severity count.
- `fingerprint` on every finding in the JSON report (same value as the SARIF partial fingerprint).
- `lms calibrate <report.json>... --actuals <project,hours csv> | --actual-hours <n>`: fits `--hours-per-point`
  from a completed migration (`Σ actual hours / Σ P50 points`), prints per-project error, mean absolute error and
  P90 coverage, warns about unmatched or zero-point projects; `-o` writes the result as JSON.
- HTML report (`-f html`): single-file dashboard with summary tiles, per-project P50/P90 effort bars, migration
  waves, rule summary, filterable findings table (works without JS), packages and baseline changes; no external
  requests, light/dark by system setting.

### Changed
- Dependencies: Microsoft.CodeAnalysis.CSharp 5.12.0, Microsoft.Extensions.* 11.0.0, Microsoft.NET.Test.Sdk 18.12.0,
  xunit.runner.visualstudio 4.0.1, coverlet.collector 10.1.1; GitHub Actions checkout v7, setup-dotnet v6, cache v6, upload-artifact v7.
- Repository-local `nuget.config` (nuget.org only) for reproducible restore independent of machine-wide feeds.
- Repository URLs point to `github.com/alexander-bedenko/LegacyMigrationScanner`.
- Dropped the `Microsoft.SourceLink.GitHub` package (pulled vulnerable `Microsoft.Build.Tasks.Git` 8.0.0,
  GHSA-23fw-v26w-5fgq); Source Link is built into the .NET 8+ SDK.

### Fixed
- Markdown report no longer renders empty code spans (literal backticks) for project-level findings.

### Removed
- Obsolete placeholder test files in the test project root.

## [0.2.0] - 2026-11-23

### Added
- Online package resolution via NuGet V3 (service index -> flat container -> nuspec target frameworks),
  multiple feeds (`--nuget-source`, private feeds), retries on transient errors, graceful degradation.
- File cache of package lookups with TTL (7 days, 1 day for "not found"), scoped per feed list.
- Rule `LMS606` (package not found on configured feeds) and online-driven `LMS601`/`LMS604`.
- SARIF 2.1.0 report (`-f sarif`, `--sarif-root`) for GitHub code scanning, with stable fingerprints.
- Packages section in the Markdown report and `packages` in the JSON report.
- `--offline`, `--cache-dir`, `--no-cache`, `--verbosity`, `--version`; exit code 130 on Ctrl+C.
- CI (build/test on Linux and Windows, format check, pack, tool smoke test), release workflow, Dependabot.

### Changed
- Async, DI-based pipeline (`IMigrationScanner`, `services.AddLegacyMigrationScanner()`), structured logging
  with source-generated `LoggerMessage`, projects analyzed in parallel.
- Central Package Management, SourceLink, deterministic builds, `AnalysisMode=Recommended` with warnings as errors.

## [0.1.0] - 2026-11-23

### Added
- CLI `lms scan` for .sln/.slnx/.csproj without building; JSON and Markdown reports.
- 39 rules: project format, System.Web, WCF, platform APIs, EF6/EDMX, configuration, packages (offline catalog).
- Effort model (log/linear scaling, P50/P90) and migration waves (topological order).
- Synthetic .NET Framework 4.8 fixture solution and xUnit test suite.

[Unreleased]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.9.0...HEAD
[0.9.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.8.3...v0.9.0
[0.8.3]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.8.2...v0.8.3
[0.8.2]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.8.1...v0.8.2
[0.8.1]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.8.0...v0.8.1
[0.8.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.6.1...v0.7.0
[0.6.1]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.5.1...v0.6.0
[0.5.1]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.5.0...v0.5.1
[0.5.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/alexander-bedenko/LegacyMigrationScanner/releases/tag/v0.3.0
