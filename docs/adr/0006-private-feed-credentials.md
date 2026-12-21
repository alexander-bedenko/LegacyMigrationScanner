# ADR 0006: Private feed credentials from one nuget.config

- Status: Accepted
- Date: 2026-12-21

## Context

Internal packages are often the most important blockers in a legacy solution: nobody else will port them. They live
on authenticated feeds (Azure Artifacts, GitHub Packages, ProGet, Artifactory). Without credentials these feeds return
401, and the packages end up `Unknown`. Teams already describe these feeds in a `nuget.config` for `dotnet restore`.
That config often comes with a credential provider or DPAPI-encrypted secrets.

## Decision

1. Opt-in `--nuget-config <file>`. The scanner reads one file. It does not walk up the directory tree or merge in the
   machine-wide config: that config can contain feeds that hang (see the repo-local `nuget.config`), so it is never
   picked up implicitly.
2. From that file it reads `packageSources` (with `<clear/>` and `<remove/>`), `disabledPackageSources` and
   `packageSourceCredentials`. Only V3 http(s) feeds are kept. Local folders, V2 feeds and URLs with user info are
   skipped with a warning.
3. Secrets come from `ClearTextPassword` with `%ENV%` expansion, or from the standard
   `NuGetPackageSourceCredentials_<name>` environment variable, which wins. Encrypted `Password` values and credential
   providers are not supported; a warning names the alternative.
4. Credentials are sent as Basic auth only to the service index's own scheme, host and port, and only over https
   (loopback http is allowed for local test feeds). Redirects drop the header (HttpClient default). A CDN-hosted flat
   container never receives the credential.
5. `NuGetCredential.ToString()` redacts the password. Warnings and errors name the source and variables, never values.
   A 401/403 becomes an `Unknown` result whose reason says how to fix it, and it is not retried.

## Consequences

- CI can scan private solutions with the same `nuget.config` it restores with: export a PAT as an environment variable.
- Developers who rely on the Azure Artifacts credential provider must export a PAT for the scan.
- The lookup cache is keyed by feed URLs only, so cached results carry no secrets.
