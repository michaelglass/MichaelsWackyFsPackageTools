# MichaelsWackyFsPackageTools

<!-- sync:intro -->
A collection of dotnet CLI tools (and one MSBuild package) that aim to make maintaining F# open-source projects a little less tedious. I build them for my own repos; they might suit yours too.

| Tool | What it does |
|------|-------------|
| [FsSemanticTagger](src/FsSemanticTagger/) | Detects API changes in your compiled DLL and determines the correct semantic version bump |
| [SyncDocs](src/SyncDocs/) | Helps keep sections of your README in sync with your docs site |
| [FsProjLint](src/FsProjLint/) | Validates repo and project structure for NuGet-publishable F# projects (fsproj metadata, SourceLink, LICENSE, and more) |
| [RefStamp](src/RefStamp/) | MSBuild guard that derives local `dotnet pack` versions from the jj/git source ref -- a dev machine cannot produce a release-shaped version |
| [JjWorkspaceTidy](src/JjWorkspaceTidy/) | Lists the stale jj workspaces of a repository, and removes them on request without losing work |

CoverageRatchet, formerly part of this collection, now lives at [michaelglass/CoverageRatchet](https://github.com/michaelglass/CoverageRatchet).
<!-- sync:intro:end -->

<!-- sync:getting-started -->
## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download) or later

### Install from NuGet

Each tool is a standalone dotnet tool. Install only the ones you need:

```bash
# Semantic versioning with API change detection
dotnet tool install -g FsSemanticTagger

# README-to-docs syncing
dotnet tool install -g SyncDocs

# Repo/project structure validation for NuGet-publishable F# projects
dotnet tool install -g FsProjLint

# Listing and removing stale jj workspaces
dotnet tool install -g JjWorkspaceTidy
```

### Quick verification

After installing, verify each tool works:

```bash
fssemantictagger --help
syncdocs --help
fsprojlint --help
jj-workspace-tidy --help
```
<!-- sync:getting-started:end -->

<!-- sync:tool-overviews -->
## Tool Overviews

### FsSemanticTagger

FsSemanticTagger inspects your compiled F# assembly to detect API changes and determines the correct version bump according to [Semantic Versioning](https://semver.org/):

- **Removed** a public type or method? That's a **breaking change** (major bump).
- **Added** a new public member? That's a **minor bump**.
- **No API changes?** That's a **patch bump**.

```bash
# Compare two versions of your DLL
fssemantictagger check-api old/MyLib.dll new/MyLib.dll

# Bump the version and tag based on the API diff since the last release
fssemantictagger release
```

See the [FsSemanticTagger README](src/FsSemanticTagger/) for release workflows and configuration.

### SyncDocs

SyncDocs helps keep documentation in sync between your README files and a `docs/` folder. Mark sections in your README with `<!-- sync:NAME:start -->` and `<!-- sync:NAME:end -->` markers, and SyncDocs copies those sections to matching targets in `docs/`.

```bash
# Check if docs are in sync (use in CI)
syncdocs check

# Update docs from READMEs
syncdocs sync
```

See the [SyncDocs README](src/SyncDocs/) for the full marker format and conventions.

### FsProjLint

FsProjLint is an opinionated checker for F# projects meant to be published to NuGet. Run it from your repo root and it discovers every `.fsproj` under `src/` and checks each one — plus repo-level requirements — for OSS readiness: fsproj package metadata, SourceLink, a LICENSE, and more. Exit code 0 means everything passed; exit code 1 means at least one check failed.

```bash
# Validate repo and project structure (use in CI)
fsprojlint
```

See the [FsProjLint README](src/FsProjLint/) for the full list of checks.

### JjWorkspaceTidy

JjWorkspaceTidy lists the [jj](https://jj-vcs.github.io/jj/) workspaces of a repository, says which can go and why each other one stays, and removes the ones that can go when you ask it to. It keeps any workspace holding a commit that has not reached trunk, or a file that is in no commit.

```bash
# What could go, and why the rest stays
jj-workspace-tidy

# Remove what can go
jj-workspace-tidy --apply
```

See the [JjWorkspaceTidy README](src/JjWorkspaceTidy/) for the rules.
<!-- sync:tool-overviews:end -->
