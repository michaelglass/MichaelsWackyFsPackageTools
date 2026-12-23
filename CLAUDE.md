# FSharpOssTooling

Monorepo containing four dotnet tools for F# OSS project infrastructure:
- SyncDocs — README-to-docs section syncing
- FsSemanticTagger — semantic versioning with API change detection
- FsProjLint — validates repo/project structure for NuGet-publishable F# projects
- JjWorkspaceTidy — lists and removes stale jj workspaces (its tests need `jj` on PATH; CI installs it with `scripts/install-jj.sh`)

CoverageRatchet lives in its own repository (https://github.com/michaelglass/CoverageRatchet); this repo consumes it as a local dotnet tool pinned in `.config/dotnet-tools.json`.

Plus one MSBuild package (not a CLI tool):
- RefStamp — local `dotnet pack` versions derive from the jj/git source ref, so a dev machine cannot produce a release-shaped version (consumed via `<PackageReference Include="RefStamp" PrivateAssets="all" />` in a consumer repo's root `Directory.Build.props`; dogfooded here via `Directory.Build.targets` importing `src/RefStamp/build/RefStamp.targets`)

## Tool Distribution

All tools are NuGet dotnet tools (`PackAsTool=true`), published via Trusted Publishing (OIDC) from `.github/workflows/release.yml`. Currently pre-release (alpha).

## Reusable GitHub Workflows

This repo exports reusable workflows consumed by other F# OSS repos:
- `michaels-wacky-build.yml` — CI pipeline (format, lint, build, test, coverage ratchet, docs)
- `michaels-wacky-release.yml` — tag-triggered release to NuGet + GitHub Release
- `michaels-wacky-docs.yml` — fsdocs build + GitHub Pages deploy

## Repo Structure

- `src/<Tool>/` — tool source code and per-tool README
- `.config/dotnet-tools.json` — local tool manifest (fantomas, fsharplint, fsdocs, coverageratchet, own tools)
- `.editorconfig` — shared editor config (4-space F#, 2-space XML/JSON/YAML, LF, UTF-8)
- `fsharplint.json` — FSharpLint config (120 char lines, naming conventions)
- `mise.toml` — all mise tasks including `lint-project` (FsProjLint) and `coverage-check`

## Build & Test

```bash
dotnet build
dotnet test
```

## Mise Tasks

```bash
mise run build
mise run test
mise run check
mise run ci
mise run format
mise run lint
mise run docs
mise run pack
```

## Conventions

- F# code formatted with Fantomas, linted with FSharpLint
- 4-space indentation
- VCS: jj (Jujutsu), not git
- Tests use xUnit v3 with Microsoft Testing Platform v2
