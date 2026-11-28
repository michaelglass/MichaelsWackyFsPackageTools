# Changelog

## Unreleased

## 0.15.0-alpha.1 - 2026-11-28

- fix: **a jj workspace of a git-colocated repository resolves to that repository's `.git`.** A colocated repo keeps no `.jj/repo/store/git`; its store names the checkout's `.git` in `git_target`. A workspace of it (remote-ci's `ci-fresh-*`) walked up to the parent and left the repository to git's own discovery, which found the PARENT worktree (every tracked path under an ignored `.workspaces/` read as gitignored) or, under `GIT_CEILING_DIRECTORIES`, nothing, so fsprojlint skipped its RepositoryUrl and gitignored-history checks (AUTOMATION-1764).

- feat: **the tags no longer wait for a second full CI run of code CI already passed.** A version-bump commit that has one parent, changes nothing but the released projects' `<Version>` elements and their changelogs over it (`bumpOnlySince`: each fsproj read at both commits and compared with its version masked, any other path refused), and whose parent passed the full CI clears its tags at once. FsHotWatch alpha.152 waited 33 minutes for CI on a 16-file version bump (AUTOMATION-1750). The bump commit's own CI still runs on main; the release reports it when it ends, and exits **3** if it went red: the packages are published, so a calling script must not re-run the release; roll forward. A wave that did not finish keeps its own exit code (1, 2). Anything the check cannot account for waits for the bump commit's own CI, as before. The README states both CI rules.

- fix!: **a release no longer waits for a second CI run of a sha that CI already passed.** The required-CI gate judged only the newest attempt on the release sha, so fast-forwarding main to a sha whose branch CI was green started a new run, and FsHotWatch alpha.152 waited 26 minutes for it (AUTOMATION-1750). The gate now judges every run of `.github/workflows/ci.yml` on the exact sha: a completed `failure`, `timed_out`, `startup_failure` or `action_required` run (or a conclusion the tagger does not know) refuses, so a red is never rerun to green; a `cancelled`, `skipped`, `neutral` or `stale` run is no verdict and is ignored (GitHub cancels a run a newer one supersedes), so a commit with only such runs waits as if its CI had not started; otherwise a completed success passes, even while another run is going; otherwise runs still going wait. Breaking: an earlier failed attempt now refuses a sha that a later attempt passed. A refusal marks each listed run "deciding run" or "considered".

- fix: **the processes the tagger starts no longer leave MSBuild worker nodes running.** A `release --dry-run` shells out to `dotnet build`, `dotnet pack` and `dotnet restore`, and runs consumer gates, all of which left `/nodeReuse:true` MSBuild nodes alive after the tagger exited, holding memory nothing would reuse. Every child process now carries `MSBUILDDISABLENODEREUSE=1`, inherited by anything it starts in turn.
- docs: `FeedPresence` no longer claims `FeedUnknown` always behaves like `OnFeed`. It does where "absent" would act (orphan re-publish, prior-release classification); where "present" would act (the post-push poll, the gate between publication waves, the consumer canary's `IsPublished`) it behaves like `NotOnFeed`, which is the safe answer there. The doc now says which, and a test pins the poll's half. No behaviour change.

## 0.14.0-alpha.28 - 2026-11-05

- fix!: **a release resumed after its bump commit was pushed no longer re-runs the consumer canary, and can finish.** On 2026-11-05 the canary passed for an FsHotWatch release, the bump commit was pushed, and the wait for its CI stopped early. The resume ran the canary again on the post-bump tree, whose CLI bundles TestPrune.Core 15.0.0 from the same release, not yet on NuGet: the canary's restore failed with NU1102, so the release could never pass it.
  - **Every canary verdict is recorded** in `~/.fssemantictagger/verdicts/`, keyed by the release plan and the consumers it ran, with the commit it ran on. A resumed release reuses a recorded **pass**, and says so, when the only change from that commit to its own is the release's bump (the plan's changelogs, and its fsprojs changed in nothing but `<Version>`). A refusal is never reused, nor a pass taken on other content; the output says why the canary runs again.
  - **The canary packs what the consumer resolves.** Besides the consumed package, every package of the same release it depends on (the publication-order graph) that is not on NuGet yet is packed into `localFeed` and seeded into the cache beside it, and while the packs run, every planned fsproj carries its planned `<Version>`, as the bump commit will. A canary run after a bump can restore its dependencies, and a candidate packed before the bump names and bundles them at the versions this release gives them.
  - **One unreadable CI answer no longer ends a CI wait.** The 2026-11-05 wait on the bump commit stopped on a single unreadable CI answer, about 30 minutes into a 54-minute budget while CI was still running (it passed after 29m45s). An unreadable answer is now asked again on the next poll; only `Release.unknownTolerance` (20) unreadable answers in a row end the wait. The budget itself was sound: in FsHotWatch's last 100 CI runs the slowest successful run took 39m37s, under twice the median.
  - `ConsumerCanary.Settings` gains `VerdictDir`; `ConsumerCanary.Verdict` gains `Reused`. New: the `CanaryVerdict` module, `ConsumerCanary.decideWith`, `ConsumerCanary.runWith`, `ConsumerCanary.PlanContext`, `ConsumerCanary.Content`, `ConsumerCanary.independentPlan`, `ConsumerCanary.seedProjectFor` and `Vcs.pathsChangedBetween`.
- fix!: **a release no longer crashes, or wastes its canary, when `main` moves while it runs.** A release ends by moving `main` to its version-bump commit, and jj refuses to move a bookmark backwards or sideways. On 2026-11-02 another agent landed on `main` during a 25-minute consumer canary; the release then died with an unhandled `System.Exception` and a stack trace, tagged nothing, and left a stray bump commit in the release workspace.
  - **Before the CI wait and the canary**, a tag-pushing release now fetches and refuses unless its base (`@-`) already contains `main@origin`, naming the commits it lacks and the remedy (`jj new main@origin`, then the same command). A failed fetch refuses too.
  - **After the canary, before the first write**, it fetches again. If `main@origin` moved by commits that touch none of the released packages (their source and bundled-dependency directories, their changelogs, and shared build inputs such as `Directory.Build.props`, `*.targets`, `global.json`, `NuGet.config`), the canary's verdict still holds: the release moves onto the new main and continues, and the bump commit's own CI still gates the tags. Otherwise it refuses with nothing written, naming the commits and the paths they touch: re-run from the new main. A base with commits `main@origin` lacks is refused rather than moved.
  - **`Vcs.commitAndAdvanceMain` returns `Result<unit, AdvanceMainError>`** (`BumpCommitFailed` or `MainRefused` naming the bump commit) instead of throwing. A refused move abandons the unpushed bump commit, or says exactly what was left and how to drop it. New: `Vcs.describeAdvanceMainError`, `Vcs.fetchMain`, `Vcs.commitsOnMainMissingFrom`, `Vcs.pathsChangedOnMainSince`, `Vcs.isAncestorOfMain`, `Vcs.moveOntoMain`, `Vcs.abandonCommit`, `Vcs.MainCommit`, and the `MainFreshness` module.
  - **`Vcs.pushMain` returns `Result<unit, PushMainError>`** instead of throwing. `MainMovedOnRemote` (jj "unexpectedly moved on the remote"/"stale info", git "non-fast-forward"/"fetch first") means main moved between the last fetch and the push: nothing is tagged, the unpushed bump commit is abandoned (or the exact `jj abandon` is printed), and the refusal says to re-run from the new main. `MainPushFailed` (authentication, network) is diagnosed like a tag push and keeps the bump commit, so re-running the same command resumes. The `--push` path and the resume path refuse the same way instead of throwing. New: `Vcs.describePushMainError`.

## 0.14.0-alpha.27 - 2026-10-30

- fix: **the consumer canary stamps the planned version on the packed package only, not on the projects it references.** The candidate was packed with `dotnet pack -p:Version=<planned>`, and a global property reaches every `ProjectReference` too. A package that references other projects of its own repository was packed with all of them restamped at its planned version: an FsHotWatch.Cli candidate bundled the in-repo TestPrune projects as `0.14.0-alpha.132` instead of their own `13.5.2`, then failed to load `TestPrune.Core, Version=13.5.2.0` at startup, so the canary refused a good release. The package's own fsprojs (its `fsproj` and `fsProjsSharingSameTag`, the ones the release bumps) now carry the planned `<Version>` while the pack runs and get their exact bytes back after it, whether it passed or failed. A package fsproj with no `<Version>` element, or that does not exist, refuses the release before packing, naming it.

## 0.14.0-alpha.26 - 2026-10-29

- fix!: **the consumer canary lets a good candidate through on a consumer with its own SDK, NuGet and workspace rules.** The first live run against a real consumer (an FsHotWatch.Cli candidate gated by a 20,000-test application) refused every good candidate, for reasons that had nothing to do with the candidate:
  - **The restore ran under the consumer's `global.json` with the releaser's SDK.** A consumer pinned to another SDK band exited 155 before its gate ran. The candidate is now put into NuGet's cache from a scratch directory under the temp directory (a `PackageDownload` of the exact version, with `localFeed` as the only source), so no consumer `global.json` is in play; the consumer's own restore finds the exact version in the cache.
  - **The local feed was written into the consumer's tracked `nuget.config`.** A consumer whose gate forbids filesystem sources in a tracked `nuget.config` was red before its tests ran. The workspace's `nuget.config` is no longer touched.
  - **The workspace could only sit beside the checkout.** A consumer whose tooling finds its main checkout only among a workspace's ancestors got no configuration there. New optional `workspace` field: a path relative to `repo` (e.g. `.workspaces/canary-fshotwatch-cli`) or absolute.
  - **Replacing a leftover workspace crashed the release** (an unhandled `IOException`, exit 134) while the previous gate's daemon was still alive in it. New optional `teardown` field: a command run in the workspace after every gate and in a leftover before it is replaced. A leftover that still cannot be removed refuses the release, naming it.
  - **A refusal's log dirtied the releasing repo** (`artifacts/consumer-canary/`), so the next release stopped on "uncommitted changes". Logs now go to `~/.fssemantictagger/logs/<releasing repo>/`.
  - **The unpublished candidate stayed in NuGet's cache** at the version the real release reuses, so a later restore on the machine could pick up the unpublished build. Every packed candidate is now evicted when the canary ends, passed or refused.
  - `ConsumerCanary.Consumer` gains `Workspace` and `Teardown` (`string option`); `ConsumerCanary.Settings` gains `ScratchDir`. `ConsumerCanary.withLocalFeed` is removed; `ConsumerCanary.seedProject`, `ConsumerCanary.defaultLogDir` and `ConsumerCanary.teardownBudget` are new.
- fix: **the NuGet wait between release waves, and the final confirmation, now wait 40 minutes, not 20.** On 2026-10-06 FsHotWatch's alpha.91 CLI package took about 36 minutes to index (145 checks at 15s). FsHotWatch's own barrier was raised to 160 x 15s for that, but the tagger still gave up after 81 x 15s, so a slow-indexing package would have stopped a release between waves. The default is now 161 checks, 15s apart (`Release.defaultNuGetMaxAttempts`), which waits at least as long as FsHotWatch's barrier. `FSHW_NUGET_PROBE_ATTEMPTS` and `FSHW_NUGET_PROBE_DELAY_MS` still override it.

## 0.14.0-alpha.25 - 2026-10-14

- fix!: **the consumer canary works off the consumer's remote `main` by default.** A consumer with no `revision` got a workspace off its local `main` bookmark, which in jj can sit behind `main@origin`, so the candidate was gated against stale consumer code. The canary now fetches first (`jj git fetch --remote origin` or `git fetch origin`) and creates the workspace from `main@origin` (jj) or `origin/main` (git). A failed fetch refuses the release. An explicit `revision` is used as written, without a fetch.
  - `ConsumerCanary.Consumer.Revision` is a `string option`; `None` is the remote's `main`.
- fix: **a consumer-canary skip is printed once.** A release with no `~/.fssemantictagger.json`, or with no consumer of the planned packages, printed the skip line twice. `ConsumerCanary.decide` no longer prints a skip verdict; the release prints it.

## 0.14.0-alpha.24 - 2026-10-05

- feat!: **`PackAsTool` and `AssemblyName` are read from the nearest `Directory.Build.props` too, not just the fsproj text.** A project marked `<PackAsTool>true</PackAsTool>` only in its `Directory.Build.props` was a release candidate but was released as a library: its referenced projects were not counted as bundled, its own changes took the API-diff path rather than the CLI-grammar diff, and the gate between release waves probed it as a library. An `AssemblyName` set only there was ignored, so the DLL path pointed at `<fsproj name>.dll`. Both now follow the rule package discovery uses: the fsproj's value, else the nearest props file's; an empty value in the fsproj overrides the props file. A project whose fsproj or `Directory.Build.props` does not parse is not a tool, and its DLL is named after the fsproj.
  - `Config.isPackAsTool` takes the repository root and the fsproj path (`isPackAsTool rootDir fsprojPath`) instead of the fsproj's text.
  - `Config.deriveDllPath` takes the repository root too (`deriveDllPath rootDir fsprojPath`). `Config.deriveDllPathFromContent` is removed.

## 0.14.0-alpha.23 - 2026-10-05

- fix: **the restorability gate between release waves no longer clears a version that is on no feed yet.** The probe restored a `PackageReference` and trusted exit code 0. When the requested version was not published, NuGet resolved the nearest higher version instead, which is only a warning (NU1603), so restore still exited 0. A ref-stamped local build in the global packages folder, such as `0.10.0-alpha.30-ref.…`, sorts above every `0.10.0-alpha.<n>`, so FsHotWatch's core package cleared the gate on its first check, minutes before nuget.org published it. The probe now downloads the exact version (`PackageDownload`, `[version]`, no dependencies) into a fresh `--packages` folder with `--no-http-cache`. It passes only when that version was restored from a remote feed, so the global packages folder, the HTTP cache and a local folder feed in the repo's `nuget.config` can no longer stand in for the feed. A private remote feed still counts. Every probe now logs its verdict, exit code, the version it resolved and the feed that version came from, the SDK, the sources, the working directory and the last 20 lines of restore output. `checkFeedPresence` uses the same probe.

## 0.14.0-alpha.22 - 2026-09-30

- fix: **finding the packages to release reads `IsPackable`, `OutputType` and `PackAsTool` from the nearest `Directory.Build.props` too,** not just the fsproj, and parses the fsproj as XML rather than matching text. A test project marked `<IsPackable>false</IsPackable>` by a `tests/Directory.Build.props` is no longer a release candidate, and a `<PackageId>` inside an XML comment no longer counts. A project that does not parse is not a candidate. FsProjLint decides which projects are packable with the same code.
## 0.14.0-alpha.21 - 2026-09-30

- feat: **an `## Unreleased` entry that opens with upper-case `BREAKING` but is not a breaking-change marker is warned about.** TestPrune's `- **BREAKING (API): Audit.ownIds → Audit.observe …**` was read as declaring nothing, and the release said the changelog "declares only a feature"; the major bump came from the API diff alone. Such an entry (`BREAKING:`, `BREAKING (API):`, `BREAKING CHANGES:`) still declares nothing, but `release` and `release --check` now print a warning naming the changelog, the entry and the accepted forms (`feat!:`, any `<type>!:`, `BREAKING CHANGE:`). Lower-case prose is not warned about.
  - `DeclaredBump.markerLevel` becomes `DeclaredBump.marker`, returning a `Marker`: `Declares level`, `UnrecognisedBreaking` or `NoMarker`. New `DeclaredBump.unrecognisedWarnings`.
  - `Changelog.UnreleasedSource.Authored` now carries the section's entry lines (`Authored of entries: string list`).

## 0.14.0-alpha.20 - 2026-09-30

- chore(deps): CommandTree 0.12.0 → 0.13.0.
- fix: **finding the packages to release skips nested checkouts.** Without a semantic-tagger.json, `release` and `init` counted every packable .fsproj under the repository, including the copies in jj workspaces or git worktrees inside it. A default jj checkout with three workspaces under `.workspaces/` found one package four times and refused with "Found 4 packable .fsproj files; create a semantic-tagger.json to configure multi-package release". The scan now skips every dot-directory (`.workspaces`, `.jj`, `.git`, …), every directory with its own `.jj` or `.git` entry (the repository root excepted), and build output (`bin`, `obj`, `artifacts`, `output`) and `node_modules`.
- feat: **the CLI grammar reads the env prefix and global flags a root command union declares.** CommandTree (from 0.13) lets a root union declare `[<CmdEnvPrefix("MYAPP")>]` and `[<CmdGlobals(typeof<GlobalFlag>)>]`, and its entry points take the declaration over whatever they are passed. The grammar now does the same: a declared prefix binds every command flag and every global flag, even when the CLI is parsed with plain `fromUnion` / `fromUnionWithGlobals`, and it is never an unknown prefix, whatever the call sites pass. A declared globals union is the CLI's global flags. A blank declared prefix binds none, as in CommandTree. Consumers that declare nothing, including every one on an older CommandTree, are still read from their entry-point call sites.
- fix: **reading a DLL no longer lists every DLL of the .NET installation.** The resolver found a DLL's references in a list of every DLL on its search paths, including every SDK and shared-framework version, built once per process. On a cold Windows machine that listing took over 10s, so whichever read came first stalled. The resolver now probes each search path for `<name>.dll` only when a reference asks for it, in the same order, and applies `PathAssemblyResolver`'s public-key-token rule. The .NET installation's directories are still listed once per process.
- fix: **every package in the release plan has one line saying why it is there.** A library bumped by its own change printed none, so FsHotWatch.Coverage, whose only change was a CoverageRatchet.Core bump and a CHANGELOG entry, appeared in the plan unexplained. Neither did a bump when no prior release reached the feed, an explicit `alpha`/`beta`/`rc`/`stable` bump of a changed package or of a first release, nor a resumed release whose `<Version>` was bumped but never tagged. They now print, for example:
  - `Bumping FsHotWatch.Coverage: own change since coverage-v0.1.0-alpha.5 — public API diffed: no public API change` (or `… against <tag>, the newest published release: an addition (…)` after skipping orphan tags)
  - `Bumping MyLib: own change since v1.0.0; `alpha` requested`
  - `Resuming MyLib: src/MyLib/MyLib.fsproj declares 1.1.0, which has no tag yet (a release bumped it and stopped before tagging). Finishing that release.`
  - New `Api.ApiChange.describe`, the verdict in words.
- feat!: **`check-api` and `release` load each DLL once for both its public API and its CLI grammar.** Each read used to build its own resolver (deps.json, .nuspec closure, referenced packages) and `MetadataLoadContext`, so every DLL was loaded twice.
  - New `Extraction` module: `readDll` (a built DLL), `readCacheRoot` / `readNuGetCache` (a cached package) and `readPrevious` (cached, else restored), each returning the API and the grammar. They replace `Api.extractFromCacheRoot`, `Api.extractFromNuGetCache`, `Api.extractPreviousFromNuGetResult`, `Api.extractPreviousFromNuGet`, `Grammar.readGrammarFromCacheRoot`, `Grammar.readPreviousGrammarFromNuGet`, `Grammar.extractGrammarFromAssembly` and `Grammar.readGrammar` (use `(Extraction.readDll dll).Grammar`). `Api.withLoadedDll` loads a DLL for any reader; `Grammar.readLoaded` and `Api.extractFromLoaded` read one.
  - `ReleaseInput`'s `ExtractPreviousApi`, `ExtractCurrentApi`, `ExtractPreviousGrammar` and `ExtractCurrentGrammar` become `ExtractPrevious`, `ExtractCachedPrevious` (a PackAsTool package, never restored) and `ExtractCurrent`.
  - A current build whose API cannot be read now stops `release` with "could not read the public API of the current build (…)" among the cannot-determine errors, and `check-api` returns that error. Both used to end in an unhandled exception.
- feat!: **`Api.ApiSignature` is a union of what a signature declares, not a line of text.** Its cases are `UnionCase(union, case)`, `TypeDecl fullName` and `Member(declaringType, signature)`. `Breaking` and `Addition` carry an `Evidence`: `Signatures(head, rest)`, or `Reason text` for a grammar or changelog verdict no signature decided. `ApiChange.lines` is the evidence as `check-api` prints it. `ApiSignature.render` prints the same lines as before, so `extract-api`, `check-api` and `release` output does not change. The diff no longer reads a signature's kind back out of its text, which misread a new case whose double-backtick name contains `::` (`case M.U::A::B`) as a case of a union `M.U::A` and released it as an addition instead of a breaking change.

## 0.14.0-alpha.19 - 2026-09-29

- chore(deps): CommandTree 0.11.3 → 0.12.0.
- fix: **the API of an FSharp.Analyzers.SDK analyzer package is read.** Such a package ships its assembly under `analyzers/dotnet/fs/` with the SDK as a private asset, so its .nuspec lists no dependency. The load context never found `FSharp.Analyzers.SDK`, and `release` stopped with "the public API of v0.1.0-alpha.7 could not be read (could not load …MichaelGlass.FSharp.Analyzers.dll: Could not find assembly 'FSharp.Analyzers.SDK, Version=0.39.2.0 …')".
  - A DLL's resolver now also searches, for each assembly it references that neither its own directory nor the .NET installation supplies, the NuGet cache package with that id: the version matching the assembly's major.minor.build, else the highest cached one, plus that package's .nuspec dependencies. For the analyzer that is FSharp.Analyzers.SDK 0.39.2, then FSharp.Compiler.Service, FSharp.Core and the rest.
  - The SDK has to be in the NuGet cache. Building the analyzer, which a release does first, puts it there. When it is missing, the API is still reported unreadable, as before.
- fix: **`release` no longer refuses a PackAsTool CLI whose previous release is in the cache but has a CLI grammar that cannot be modelled.** It said the package was not in the local NuGet cache, even when it was, and the same error came back on every run. Example: FsHotWatch.Cli 0.14.0-alpha.79 has four candidate root command unions, because four flag unions carry a `[<CmdArg>]`.
  - A previous release that was read, but that is not a CommandTree consumer or has no single root command union, now leaves nothing to diff the grammar against. The public API diff decides the bump, as for a library. A `note:` line names the release and the reason, for example `it has 4 candidate root command unions (…)`. `check-api` prints the same note for either DLL.
  - A previous release that cannot be read (not in the cache, no DLL, or a DLL that will not load) still fails closed. The message now gives the reason, and its fix command passes the version, not the tag: `dotnet tool install --tool-path <tmp> <id> --version 0.14.0-alpha.79`. `dotnet tool install` rejected the old `--version cli-v0.14.0-alpha.79`.
  - `Grammar.readGrammar`, `Grammar.readGrammarFromCacheRoot` and `Grammar.readPreviousGrammarFromNuGet` return a `GrammarRead`: `GrammarModelled`, `GrammarNotModellable reason` or `GrammarUnreadable reason`. They replace `extractGrammarFromCacheRoot` and `extractPreviousGrammarFromNuGet`. `ReleaseInput.ExtractPreviousGrammar` returns a `GrammarRead`.
- feat: **the CLI grammar diff includes the environment variables flags read.** CommandTree's `…WithEnv` / `…AndEnv` entry points also set a flag from `<prefix>_<suffix>` when the command line does not, and `[<CmdEnvRaw(name)>]` sets it from `name`. The grammar did not model these names, so renaming or removing one never bumped. Each `FlagSpec` now has `Env: EnvBinding option`. A new binding is an addition; a removed or renamed one is breaking. **This can raise bumps that did not happen before** for CLIs that bind env vars.
  - The prefix is the string literal passed at the entry point's call site, read from the IL. When it is computed, or when different call sites pass different literals, the binding is `EnvVarUnknownPrefix suffix`, not a guess. Then only the suffix is compared, and `check-api` and `release` print a `note:` line naming the affected flags. New `Grammar.caveats`.
  - As in CommandTree: a command flag's `[<CmdEnvRaw>]` name is bound even without an `…Env` entry point, and a global flag reads env vars only through `…AndEnv`. `fromUnionWithEnv` / `tryFromUnionWithEnv` are recognised as well.
- fix: **a Debug build and a Release build of the same source have the same API.** `extract-api` and `check-api` listed members the compiler invents, for example the public `Shell::<Bind>__debug@116` copy of an inlined function that a Debug build emits and a Release build does not, and the `<>f__AnonymousType…` types anonymous records compile to. Diffing a Debug build against a Release build therefore reported changes that were not in the source. A type or member is now left out when it carries `[<CompilerGenerated>]` and its name contains `<`, `>`, `@` or `$`. Neither test is enough alone: F# also marks the `Equals`/`CompareTo`/`GetHashCode` it derives `[<CompilerGenerated>]`, and a double-backtick name can contain `<`. A public member that exposes an anonymous record is still compared through its signature.
  - F# operators (`op_Addition`, module-level `(|>>)`), active patterns (`|Even|Odd|`, `|Positive|_|`) and event `add_`/`remove_` methods are now API signatures. They were left out because they are special-name methods, like property accessors. Only property accessors are skipped now. **This can raise bumps that did not happen before:** removing or changing a public operator or active pattern is now a breaking change.
- feat: **the CLI grammar diff includes global flags.** A consumer that parses with `CommandReflection.fromUnionWithGlobals<Command, GlobalFlag>` (or the `try…` / `…AndEnv` variants) accepts the `GlobalFlag` cases before or after any command, but the grammar only modelled the command union, so adding, removing or renaming a global flag never bumped. Global flags now follow the rules for a command's flags: an added one is an addition; a removed or renamed one, or one made single-occurrence again, is breaking. **This can raise bumps that did not happen before** for such consumers (CoverageRatchet's `--file` is one).
  - The globals union is the type argument the consumer passes alongside its root command union at that call site, read from the assembly's generic instantiations. A globals case needs no CommandTree attribute, so the union cannot be recognised by its shape. A root passed with two different globals unions gets none, rather than a guess.
  - `Grammar` gains `GlobalFlags: FlagSpec list`.
- fix: **a new type inside an existing module is an addition, not a breaking change.** The API diff read any new nested type `Parent+Child` whose `Parent` already existed as a new union case. Modules compile to classes too, so CoverageRatchet.Core's new `Cobertura.ReaderOptions` and `Cobertura.Report` made a purely additive release read as breaking, and the report named the first added signature (`readReports`), not the type that triggered it.
  - Union cases are now read from the `CompilationMapping(SourceConstructFlags.UnionCase)` attribute the F# compiler puts on each case's factory, the metadata `FSharpType.GetUnionCases` reads. Each public case is its own signature, `case <Union>::<Case>`, in `extract-api` and `check-api` output. A new case on a union that already had public cases is breaking and heads the report; a new union, or a new type in a module, is an addition.
  - **This can raise bumps that did not happen before:** a new fieldless case (`| Windows`), a new case on a struct union, or a second case on a single-case union has no nested type, so the old check missed it and released it as an addition. A union with a private representation has no public cases, so a new case on it stays non-breaking.
  - A breaking report lists only breaking signatures, cases first, then types, then members. `check-api` marks them `!` instead of `-`, since a new case is breaking without being removed.
  - New `Api.extractFromTypes`, the signature extraction `extractFromAssembly` runs over a loaded assembly's exported types.
- fix: the consumer canary no longer stalls a release after a gate ends while a process the gate started still holds its output open: a build server or daemon the gate leaves running, or, on Windows, a child that survives the timeout kill. It reads the remaining output for up to 5s (`Shell.drainGrace`), then notes in the gate log that the log may be missing its last lines and reports the gate's outcome. Before, it waited for every such process to exit. New `Shell.runLoggedWithin` takes the grace period.
- fix: on Windows, a consumer-canary gate that runs past its budget no longer leaves the processes it started running. `Process.Kill(entireProcessTree = true)` ended the gate's Git for Windows `sh` but not its MSYS2 children (the build, the test run), which are not in the process tree .NET walks. The gate now runs in a Job Object that ends every process in it when closed: on timeout, and, for a gate that exits on its own, once `runLogged` returns. Linux and macOS are unchanged.
- fix: reading a DLL's API or CLI grammar lists the .NET installation's reference assemblies (every SDK and shared-framework version under `DOTNET_ROOT`) once per process instead of once per DLL. A release reads several DLLs, and each listing took about 9s on a cold GitHub Windows runner.
- fix: `release` no longer sets `GIT_DIR` on its own process while it asks git and `gh` about the remote. A git started elsewhere in the process meanwhile inherited it and failed with `this operation must be run in a work tree`. The git store now goes to each `git` and `gh` process the release starts, through the new `Shell.runWithGitDir`; in a jj checkout without a colocated `.git` that includes the local git fallbacks, which before could only answer `not a git repository`.

## 0.14.0-alpha.18 - 2026-09-29

- fix: JSON the tool writes (its config and the consumer-canary config) uses `\n` line endings on every platform, not `\r\n` on Windows.
- fix: the consumer-canary gate runs its command through `sh` from `PATH` instead of `/bin/sh`, so it also works on Windows.
- fix: **the "no workflow run yet" message prints a check command that works.** It said `gh run list --branch <tag>`. From a jj checkout with no colocated `.git`, `gh` could not find the repository and answered "failed to determine base repo". The command also listed runs of every workflow on the tag, not only the publish workflow the poll had asked about.
  - The message now prints the poll's own query for each tag and publish workflow, followed by the repository from the `origin` remote: `gh run list --branch <tag> --workflow <path> --repo <owner/repo>`. `--repo` is omitted when `origin` is not a GitHub URL.
  - The "MISSING TRIGGER … Re-push one at a time" error comes from 0.14.0-alpha.7 and earlier, which asked GitHub once, three seconds after the push. A repo that still prints it needs a newer pin of this tool.
- feat: the CLI grammar diff follows CommandTree 0.9+. Making a consumer's flag repeatable (`[<CmdFlag(Repeatable = true)>]`) is an addition and making it single-occurrence again is breaking; before, neither bumped. A list positional reads as optional, since CommandTree now binds zero trailing values to the empty list. `FlagSpec` gains `IsRepeatable`.
- chore(deps): CommandTree 0.8.1 -> 0.11.3. An unknown command that is a near-miss of a real one now ends with a suggestion, e.g. `Unknown command 'relase'. Did you mean 'fssemantictagger release'?`; commands, flags and help text are otherwise unchanged.
- chore(deps): bump `System.Reflection.MetadataLoadContext` 10.0.10 → 10.0.12.

## 0.14.0-alpha.17 - 2026-09-28

- fix: **a resumed release no longer leaves a bumped dependency unpublished.** A release tags every bumped package locally before it waits for CI on the bump commit. When that wait gave up, the re-run treated a package with no changes since its local, never-pushed tag as released unless the feed answered a definite "absent". An unreachable feed, or a restore that found the version in a local package cache, answered otherwise. In FsHotWatch's alpha.73 release this pushed the plugin's and the CLI's tags but never core's, so a published plugin named a core version that was not on NuGet.
  - A tag the remote does not have (`git ls-remote --tags origin`) is now an unfinished release: the re-run pushes it at the same version, in dependency order, whatever the feed says. An unlistable remote leaves the decision to the feed, as before. New `Vcs.remoteTags`.
  - New preflight in `release` and `alpha`, before anything is written or pushed. The release refuses when a package's declared `<Version>` has no tag, a tag that was never pushed, or a pushed tag whose package is not on NuGet, and this release would not publish that version. The refusal names the package, the version and the repair (for example `jj git push --tag core-v0.10.0-alpha.55`). It applies only when another package in the repo depends on the unpublished one. Otherwise it is a warning, and moving past an orphan tag works as before. `--publish` skips the preflight.

## 0.14.0-alpha.16 - 2026-09-27

- fix: **the wait for CI on the release commit is sized from the repo's own CI history.** It was a fixed 15 minutes announced as "expected, ~1-2 min", and a repo whose CI takes 15.5-17.7 minutes timed out on every release started right after a push.
  - The budget is twice the median duration of the last 10 successful runs of `.github/workflows/ci.yml` (`gh run list --status success`), never less than 5 minutes. With no successful run it is 5 minutes; when the history cannot be read, the old 15.
  - The wait's first line now prints the expectation and the budget ("expected ~16m39s, the median of the last 8 successful CI runs; giving up after 33m18s") instead of "~1-2 min".
  - New `ciTimeoutMinutes` in `semantic-tagger.json` sets a fixed budget and skips the history. Red CI and a timeout still refuse the release. New `CiWait` module, `Vcs.successfulRunDurations`, `ToolConfig.CiTimeout`; `ReleaseInput.CiMaxAttempts` is replaced by `ReleaseInput.CiWait`.

## 0.14.0-alpha.15 - 2026-09-26

- fix: **a change to a `fsProjsSharingSameTag` project releases its package.** Change detection read only the primary `fsproj`'s directory and its `<ProjectReference>` closure, so a fix confined to a CLI shipped under a library's tag printed `Skipping <package>: no changes since <tag>` and never shipped.
  - Every fsproj behind the tag is now the package's own source: `release` and `release --check` look at each one's directory, and the bundled-dependency closure (`packageDepDirs`), which also feeds the commit summaries derived for `## Unreleased`, is the union of every one's closure. A project in any package's `fsProjsSharingSameTag` is now a dependency boundary for other packages, as a primary `fsproj` already was.
  - The rule for the bump: a sharing project's change is an own change (its changelog is validated strictly), and the computed bump still comes from the primary's API and CLI grammar diff only, so a change confined to sharing projects is a patch unless a changelog behind the tag declares more with `feat:` or `feat!:`. New internal `Release.packageFsprojs` and `Release.packageOwnDirs`.

## 0.14.0-alpha.14 - 2026-09-25

- feat: **a consumer canary runs configured consumers' gates on the release candidate before any tag is pushed.** The release gate is the repo's own suite on its own tree, and three FsHotWatch releases in one day shipped regressions that only a consumer's gate could see.
  - New machine-local `~/.fssemantictagger.json`: a `localFeed` and a `consumers` list of `{ package, repo, pin, gate, timeoutMinutes, revision? }`. After the plan is decided and the changelogs validated, and before the fsproj is bumped or anything is committed, tagged or pushed, each planned package with a consumer is packed at its planned version into the feed (`-p:Version`, `-p:ReleaseBuild=true`) and its NuGet cache entry evicted; then per consumer a fresh workspace (`jj workspace add` or `git worktree add --detach`, from `revision`) beside the checkout gets the pin bumped — a `dotnet-tools.json` `"version"` or an MSBuild `<PackageReference Version>`, every other byte kept — and a `nuget.config` naming the feed, is restored, and runs the gate through `/bin/sh -c` with its output in `artifacts/consumer-canary/<package>-<version>-<consumer>.log`.
  - A non-zero gate, a timeout, or any earlier failure refuses the release (exit 1) naming the consumer, the exit code or budget, the log and the workspace, which is left for inspection. No config, or no consumer of the packages being released, skips with a note naming the path. `--dry-run` lists the consumers that would run. New `--skip-consumer-canary` is break-glass: it prints loudly and the release output records the skip. New `ReleaseInput.Canary` seam (`ConsumerCanary.Settings`) and `Shell.runIn` / `Shell.runLogged`.

## 0.14.0-alpha.13 - 2026-09-24

- feat: **a tagger too old to honour a declared bump refuses to release.** Two repos were still pinned to 0.14.0-alpha.4 and 0.14.0-alpha.10, where a `feat!:` entry in `## Unreleased` is never read and the declared breaking change ships as whatever the API diff computes.
  - `DeclaredBump.introducedIn` (0.14.0-alpha.12) is the one place the minimum is written down, and `DeclaredBump.requireSupport` compares the running build's own version against it, ignoring SourceLink's `+<sha>` and a RefStamp `-ref.` suffix. A version that cannot be read is refused rather than trusted.
  - `release`, `alpha`, `beta`, `rc` and `stable` check this before reading the config or building; the refusal names the running version, the minimum, why it matters, and the manifest to pin. `init`, `extract-api` and `check-api` are unaffected.

- fix: **the gate between publication waves waits for the dependency to be restorable, not merely indexed, and NuGet is asked about each package once per wave.** The gate cleared as soon as nuget.org's flat container listed the version, but the index lists a version minutes before a restore of it succeeds (measured on FsHotWatch: four minutes for a CLI), and the next wave's nuspec names that exact version. A consumer that ran its own restorability barrier after `release` was then asking the same question twice per wave, once weakly by this poll and once properly by the barrier — up to 40 minutes on one fact.
  - New `Api.checkRestorable`. For a library the `dotnet restore` probe decides alone: the index listing a version does not pass a package the probe cannot fetch, and a privately published package passes without the public index listing it. For a `PackAsTool` package a `PackageReference` probe always fails NU1212, so the flat container decides instead. New `ReleaseInput.CheckRestorable` seam (`isTool -> packageName -> version -> FeedPresence`), separate from `CheckFeedPresence`, whose question ("is it published") the orphan-tag detection and the last wave's confirmation still ask.
  - The contract with a consumer's own barrier: pass `--skip-nuget-wait` when a stronger check follows this command (FsHotWatch's `scripts/wait-for-nuget.fsx` installs and runs the published tool). The inter-wave gate is then the only question asked about a wave with dependents, and the barrier the only one asked about the last wave. The flag never lifts the gate. The README's flag text, publication-order steps and exit-code summary now say which probe each wait uses.

## 0.14.0-alpha.12 - 2026-09-17

- fix: **a package is no longer published before a separately released dependency that ships in the same release.** Tags were pushed in `semantic-tagger.json` order with nothing waiting between them, and each tag starts its own Release run. On FsHotWatch the CLI is listed before `FsHotWatch.TestPrune`, which it references; both runs started within two seconds of each other, and TestPrune reached NuGet first only because its run happened to finish 37 seconds sooner.
  - New `ReleaseOrder` module. `ReleaseOrder.fromConfig` reads each package's `<ProjectReference>` closure (its own fsproj and its `fsProjsSharingSameTag`) and builds a `ReleaseGraph` of which packages depend on which, directly or transitively. `ReleaseOrder.build` is the pure part and refuses a dependency cycle (naming the loop), an fsproj claimed by two packages, or two packages with one name. `ReleaseOrder.waves` groups the packages being released so each dependency is in an earlier wave than its dependents; packages that do not depend on each other share a wave and keep their config order.
  - `release` builds the graph before any write and exits 1 if it is refused. Tags are then pushed wave by wave: each wave's publish runs are confirmed, and the exact versions must be on NuGet before the next wave's tags are pushed. If they do not appear in time, the dependents' tags are held back (listed as `held back:`) and the release exits 2; running the same command again resumes. If a dependency's tag push or publish run fails, its dependents' tags are not pushed.
  - `--skip-nuget-wait` now skips only the confirmation of the last wave. The wait between a dependency and its dependents cannot be skipped. The help text, which still said the poll never changes the exit code, is corrected.
  - `--dry-run` and the release plan print the publication waves when there is more than one.
  - `Config.transitiveProjectRefFsprojs` (every fsproj reachable through `<ProjectReference>`) and `Config.repoRelativeFsproj` are new. `transitiveBundledRefDirs` now uses the same traversal and returns the same result.

- feat: **a breaking change declared in the changelog can no longer ship as a patch.** The API diff cannot see a changed `[<Literal>]`, which is inlined into consumers when they compile. A package changed its `SchemaVersion` literal, declared it with a `feat!:` entry, and `release` planned a patch because it never read that entry.
  - `release` in auto mode now reads the entries it will publish (the authored `## Unreleased` section, or the entries derived from commit summaries when the section is empty) for conventional-commit markers at the start of an entry. `<type>!:` or `BREAKING CHANGE:` sets a floor of a breaking change, and `feat:` a floor of an addition. The bump is the stronger of the declared and the computed change, taken across every changelog behind the tag.
  - Every disagreement is printed, in either direction: when the changelog raised the bump, and when the API diff found more than the changelog declares. A changelog with no markers bumps exactly as before.
  - New pure module `DeclaredBump` (`markerLevel`, `declare`, `strongest`, `floor`) and `Changelog.promotedEntryLines`.
  - Comparing `[<Literal>]` values in the API diff was considered and deferred: it would major-bump every package whose internal constants move, to catch only an author who forgot to declare.

## 0.14.0-alpha.11 - 2026-09-16

- fix: **`release --check` no longer certifies a changelog that promotion does not deliver, and a dependency bump can no longer vanish from a release's changelog**. Releasing `SqlHydra.Query.Pgvector` 0.1.0-alpha.5, `alpha --check` passed on its stated contract of an Unreleased entry "authored or derivable", while promotion copied only the authored block and derived nothing from the other 14 commits. The published changelog omitted the one change a consumer could observe: `SqlHydra.Query` 4.1.0-beta.2 → 4.1.0-beta.3.
  - One plan, two readers. `Changelog.planPromotion` computes what promotion will write (`PromotionPlan`: `Source = Authored | Derived of bullets`, plus `DependencyBullets`), `Release.promotionPlans` builds it per changelog, and both `--check` and the release use it. `--check` now prints the plan, so what it reports is what gets written.
  - Consumer-visible dependency changes are derived from the fsproj, not from prose. `Changelog.packageReferences` reads the `<PackageReference Include Version>` items (skipping `PrivateAssets="all"`, `Update` and versionless items), `Vcs.fileAtRevision` reads the fsproj at the last tag, and each addition, removal or version change gets a `- build(deps): ...` bullet after the section's entries unless the section already names the package and its new version. This applies to authored sections too, and an empty section whose only change is a dependency bump now passes and promotes that bump.
  - The commit-summary contract is narrowed to what is delivered. An authored section is promoted as written and commit summaries are not merged into it; they are used only when the section is empty. The check's pass message, `--help` and README now say so, including that a pass does not mean an authored section covers every commit.
  - **Breaking (API):** `Changelog.promoteOrDerive` is removed; use `planPromotion` then `applyPromotion`.

## 0.14.0-alpha.10 - 2026-09-16

- fix: **an assembly the tagger cannot load is no longer reported as an unpublished version, so a release is diffed against the baseline it actually follows**. Releasing `MichaelGlass.FSharp.Analyzers` 0.1.0-alpha.5 printed `... package for tag v0.1.0-alpha.N is not on the feed (orphan tag ...)` for alpha.1 through alpha.4, all of which are on the feed. Each one's assembly failed to load (`Could not find assembly 'FSharp.Analyzers.SDK'`), the extractor turned that into `AbsentOnFeed` after a successful restore, and the release skipped the tag and walked back to an older baseline. A too-old baseline can make the computed bump too small, so a breaking change could ship as a patch with no signal.
  - **Breaking (API):** `Api.PreviousApiResult` no longer claims anything about publication. `AbsentOnFeed` is gone. It is replaced by `Unreadable of reason` (the package is in the cache but ships no assembly, or its assembly will not load; the reason names the assembly and the load error) and `NotRestorable of reason` (restore reported NU1101/NU1102). `Api.extractFromCacheRoot` / `extractFromNuGetCache` return a `CachedApi` (`NotCached` / `CachedRead` / `CachedUnreadable of reason`) instead of an `option`. A restore that succeeds but leaves nothing in the cache is now a `FetchError` (the release aborts) and no longer counts as absent.
  - Absence is decided only by the feed. Release classifies each prior tag as a `PriorRelease`: `PublishedWithApi`, `PublishedUnreadable of reason`, `NotPublished` (only when `CheckFeedPresence` answers `NotOnFeed`, the same test `isOrphanRelease` uses), or `Unknown` (a transient error). A real orphan still gets the warning and is skipped. When the feed cannot be reached, the tag counts as published.
  - A published previous release whose API cannot be read stops the walk back to older tags. If the diff decides the next version (a stable or RC release), the release **fails closed** before any writes, naming the tag, the assembly and the dependency that did not resolve. If the diff cannot change the next version (alpha/beta, where the pre-release counter moves regardless), the release goes ahead and prints a line saying the API was not read.

## 0.14.0-alpha.9 - 2026-09-16

- fix: **a workflow run that has not appeared YET is no longer reported as a missing trigger.** On 2026-09-16 `release` pushed `v0.1.0-alpha.5`, heard "no run" from GitHub, and exited 1 with `MISSING TRIGGER` — while the Release run registered seconds later and went green; the natural recovery, re-pushing the tag, would have published the version twice.
  - The post-push poll is now written over a typed `Vcs.TagRunAppearance`: one question answers `Appeared of runs` or `NotYet of elapsed * answered`, and a single ask **cannot** produce `Absent` — only the poll can, via `settleAppearance`, once its budget is spent. "No run yet" and "no run will appear" are different constructors rather than the same answer read at different times.
  - The window is widened from 5 to **10 minutes** (121 asks, 5s apart) and is configurable with `FSST_RUN_POLL_ATTEMPTS` / `FSST_RUN_POLL_DELAY_MS` (`Vcs.tagPushPolicyFromEnv`). It stays bounded so a genuinely orphaned tag is still reported.
  - Exit codes are unchanged: `0` when every tag has a run, `2` when a run has still not appeared after the budget (the message says the tag IS pushed, the run may still be starting, and NOT to delete and re-push), `1` only for a push that failed or a run that exists and already failed.
  - The second defect found in the same release, the changelog `--check` contract, is not part of this change (fixed in 0.14.0-alpha.11).

- fix: **the NuGet confirmation poll now waits as long as the index actually lags.** After a healthy release it printed `Timed out waiting for <pkg> <ver> on NuGet after 40 attempts` and `Release NOT CONFIRMED`, exit 2 — measured three times on FsHotWatch (2026-09-15/16), the package indexes 6-15 minutes after the Release run, and 40 x 15s = 10 min gave up inside that window.
  - The default budget is **20 minutes** (81 checks, 15s apart), matching the 80 x 15s barrier FsHotWatch raised for the same reason, and reads the same overrides: `FSHW_NUGET_PROBE_ATTEMPTS`, `FSHW_NUGET_PROBE_DELAY_MS` (`Release.nuGetPollFromEnv`).
  - The give-up prints the **measured** wall-clock wait (`Release.waitForNuGetTimed`), never the configured budget, and its text names the evidence: the tags are pushed and each has a Release run; NuGet's index lags; re-running the same release command **resumes** rather than publishes twice. The exit code stays `2` (fail-closed), but the message no longer reads as a failed publish.
  - The `--skip-nuget-wait` README text, which still claimed the poll "never changes the exit code (a timeout warns and still exits 0)", is corrected — that has been false since 0.14.0-alpha.5.

- fix: **the post-push tag check consults only the workflows that publish.** It read every run the tag triggered, and this repo's docs workflow declares `concurrency: group: docs-${{ github.sha }}` with `cancel-in-progress: true` — so on a multi-package release, where every tag points at the same version-bump commit, all but one docs run per commit are cancelled by design, and the tagger refused the release with `fssemantictagger-v0.14.0-alpha.8 — Deploy Docs finished CancelledConclusion` while the Release runs were healthy. That cost a real release on 2026-09-15 and would have recurred on every multi-package release.
  - **The classification is unchanged and still fail-closed**: a completed run whose conclusion is not a known success is a failure. What changed is which runs it is applied to. A new `publishWorkflows` setting in `semantic-tagger.json` (default `[".github/workflows/release.yml"]`, the path both this repo and FsHotWatch use) names the publishing workflows by PATH — the same identity the commit check already uses for `.github/workflows/ci.yml` — and `gh run list --branch <tag>` is asked `--workflow <path>` for each. A run from a workflow outside that set never reaches the check: `Vcs.TagRunState` now carries the `PublishWorkflow` it was asked about, and there is no way to build one from any other workflow, so the scoping is in the type rather than a name comparison inside the classifier.
  - A tag whose only runs are from non-publishing workflows is now correctly "no run yet" rather than "a run exists"; the release no longer goes on to wait for a package no workflow was building.
  - The refusal names the workflow that refused, by path, and says that other workflows' runs on the tag were not consulted. An empty `publishWorkflows` is rejected when the config is read, before the version bump, because it would make every tag unconfirmable.

## 0.14.0-alpha.8 - 2026-09-15

- fix: **the post-push poll no longer gives up before GitHub has registered the workflow run.** It asked once, three seconds after pushing the tag, and reported the answer. GitHub registers a tag-push run seconds later rather than instantly, so on 2026-09-04 three healthy FsHotWatch releases — core `0.10.0-alpha.28`, Fantomas `0.7.0-alpha.23` and Cli `0.14.0-alpha.42` — were each declared broken while their Release workflows were already running, and each needed a human to work out which half of "the release did not happen / the release happened and the poll gave up" they were looking at. The poll now keeps asking for five minutes (5s x 60), and an unanswerable `gh` is retried like an absent run rather than settled as one.
  - **The advice was the dangerous part.** The give-up printed `git push origin :refs/tags/<tag> && git push origin <tag>`. Following it after a run *had* registered deletes a tag that is mid-publish and pushes it again — a second Release run for a version that is already going out. That remedy is gone. The message now says not to touch the tag, gives the two places to look (`gh run list --branch <tag>`, the Actions tab), and points out that a genuinely runless tag is an orphan the next `release` invocation detects and resumes on its own.
  - **Three outcomes, three exit codes**, the convention already used for the NuGet wait, applied one stage earlier: `0` every tag has a run, `1` the release demonstrably did not happen (a push failed, or a run exists and has already finished without publishing), `2` the tags are on the remote and no run has appeared yet. `2` and not `1` is the point — "I stopped waiting" is not "it failed", and the old code returned `1` for both.
  - **The reported wait is measured, not the budget.** A sibling repo shipped the version of this where the give-up text was formatted from the bound, so a refusal that never slept claimed it had waited thirty minutes. The number comes off a `Stopwatch`, and a test fails if it starts coming off the attempt count.
  - **A run that already failed is no longer read as confirmation.** The check counted runs, so on a resumed release the previous attempt's red run answered "yes, a run exists" and the release went on to wait for a package that was never coming. The poll now reads `status` and `conclusion`; a completed run whose conclusion is not a known success (`failure`, `cancelled`, `timed_out`, `action_required`, anything unrecognised) is a failure, while `skipped` and `neutral` companion workflows are not.

- refactor: `Vcs.pushTagsAndConfirm` takes a `TagPushPolicy` record instead of two bare ints. The push retry and the run poll are different waits for different reasons, and `run 3 3000 5000 60` cannot be checked by eye. `Vcs.runCountForRef` is replaced by `Vcs.runStatesForRef`, which returns what the runs say rather than how many there are.

- fix: the FsSemanticTagger test project runs its collections serially. `withCapturedConsole` swaps the process-wide `Console.Out`, so a test that captured output could and did collect another test's `printfn` — a latent race that surfaced the moment the release tests stopped spending three seconds asleep inside the tag push. The suite still finishes in under three seconds.

- fix: release CI preflight now gates on the exact-SHA `.github/workflows/ci.yml` workflow and its newest run attempt, instead of treating every workflow or every historical attempt on that commit as part of the gate. A successful rerun can resume `release --only` even when an older CI attempt failed or same-SHA Release/Docs workflows are incomplete. Refusals list run IDs, attempts, workflow IDs, timestamps, statuses, conclusions, and the authoritative-attempt decision.

- fix: a tag push failure now stays distinct from a tag that reached GitHub but started no workflow. The release command no longer claims a failed tag is already remote; it explains how to resume after fixing the transport, or how to restore the last published versions when abandoning the release.

## 0.14.0-alpha.7 - 2026-08-30

- fix: release CI polling now treats completed `skipped` and `neutral` workflow runs as non-required once at least one run has genuinely succeeded, so tag-only jobs no longer leave a fully completed release waiting forever. A skipped/neutral-only run set still cannot pass, and failures or cancellations still fail the release.

## 0.14.0-alpha.6 - 2026-08-25

- fix: **a tag push now goes through `jj`, and a push that fails no longer aborts the process mid-release.** Three defects in one function, all observed on two real release attempts.
  - **The push used raw `git`.** In a jj repo with an HTTPS remote and no git credential helper, `git push` has no way to authenticate — while `jj git push` authenticates in exactly that environment, which is why every other operation in the repo worked and only the release failed. The push now prefers `jj git push --tag` and keeps raw `git` as a fallback, so a checkout with no `jj` still works. That fallback is not incidental: "prefer jj" quietly becoming "require jj" would be a worse defect than the one being fixed, and a test pins it.
  - **The error named the wrong thing.** git's generic `Please make sure you have the correct access rights and the repository exists` is SSH-flavoured, and *both* of its readings were false here: the SSH agent was loaded and answering, and the account had access. The remote was HTTPS, so the agent was irrelevant to a push that never used SSH. Each false reading cost real time to rule out. The failure now reports the remote URL, its protocol, whether a credential helper is configured, and the fix that matches that cause (`gh auth setup-git`).
  - **A push failure killed the process.** It was a `failwith` that escaped to `main` and ended in SIGABRT — *after* the version-bump commit had already been created and pushed. Two attempts died that way and left in-tree versions ahead of the newest published tag with no tags to explain them; recovery meant hand-resetting nine version fields. A push failure is an expected condition, so it is now reported through the same channel a missing trigger uses, which the caller already turns into a non-zero exit with instructions.
  - A tag that never reached the remote stays distinct from one that arrived and triggered nothing — the operator's next move differs — so the code never asks GitHub about a tag it knows did not land.

## 0.14.0-alpha.5 - 2026-08-19

- fix: **a release that gives up waiting for NuGet no longer reports success.** `waitForNuGet` returned `false` on timeout and the caller did `|> ignore` and returned `0`, so a partial release exited green and the operator found out by diffing tags against nuget.org by hand. It now returns **the packages it could not confirm**, and the release **exits 2** naming each one plus how to resume (`gh run rerun <id> --failed`).
  - **Three outcomes, three exit codes** rather than collapsing to pass/fail: `0` confirmed on the feed, `1` the publish demonstrably failed (CI red, tags not pushed), `2` the tags went and the packages have not appeared within the window. **`2` and not `1` is the point** — "I stopped waiting" is not "it failed": the packages may land minutes later, and calling that a failure would train people to re-run a release that already succeeded.
  - The old behaviour was **pinned by a test asserting it** — `release - NuGet wait timeout does not change the exit code`, commented "Timeout is a convenience-wait failure; the release succeeded." Half of that is sound (the tags *are* pushed); the conclusion was not. That test now asserts `2`, and a positive control asserts a fully-confirmed release still exits `0` so the fix cannot degenerate into "always fail".

- fix: **resuming a release no longer crashes on the very tag it exists to re-point.**
  Resuming an in-progress release means moving a tag, not creating one: an orphan tag —
  one whose package never reached the feed — already exists by definition, so the resume
  path always re-points. Neither backend moves a tag unasked. `jj tag set` refused with
  `Error: Refusing to move tag`, and the `git tag -a` fallback beneath it would have
  refused with `tag already exists`. In a non-colocated jj checkout there is no root
  `.git` at all, so the fallback did not refuse — it aborted with `fatal: not a git
  repository`, turning a recoverable "won't move that tag" into a hard crash *mid-release*,
  with the version bump already committed and pushed and not one tag created. Observed
  live releasing FsHotWatch. `tag set` now passes `--allow-move`, and the git fallback
  passes `-f`.

- fix: **a tag that cannot be created no longer reports only the fallback's error.**
  When `jj tag set` failed and the `git` fallback failed too, the abort quoted git
  alone — so in a jj repo, where the fallback can never work, every tagging failure
  surfaced as `fatal: not a git repository`: true, useless, and naming the wrong VCS
  while discarding the jj error that is the actual diagnosis. Both are now reported.

## 0.14.0-alpha.4 - 2026-08-17

- feat: **a changelog merge that buries a `## Unreleased` callout now fails structurally.**
  A callout — a blockquote opening with a heading (`> ### ⚠️ Read this first`) or a GitHub
  alert marker (`> [!WARNING]`) — must be the first content of `## Unreleased`. A merge that
  keeps both sides of an `## Unreleased` conflict prepends the incoming entries *above* it, so
  the one block whose job is to be read first stops being read first: no conflict marker, no
  duplicate entry, no empty section, nothing that "resolved cleanly and gated green" could
  catch. `release` (before any writes) and `release --check` now report it, naming the callout,
  its line, and where to move it back to.

  Narrow on purpose: a plain `> quoted line` is not a callout and is ignored wherever it sits,
  blockquotes inside fenced code are sample text, and only `## Unreleased` is checked — verified
  against every `CHANGELOG.md` in four consuming repos (25 files, 636 sections) with zero flags,
  and against the five FsHotWatch revisions where the burial actually happened, all five flagged.
  The checked set is each package's changelog plus the repo-root `CHANGELOG.md` when one exists:
  in a multi-package repo the root file is the reader-facing aggregate the tool never promotes,
  and is exactly where a callout lives. There is no opt-out — a flag would be flipped by the
  person mid-merge, which is the person the rule exists for.

## 0.14.0-alpha.3 - 2026-08-17

- fix: **a release no longer claims success when a pushed tag triggered nothing.**
  `release` printed "Tags pushed. GitHub Actions will handle the release." and exited `0`
  as soon as the pushes returned — an assertion about something nobody had checked. A tag
  can land on the remote and create no workflow event at all, and then that line is the
  only trace of a release that built and published nothing. Observed live: seven tags
  pushed in one command produced **zero** runs while all seven were present on the
  remote; the same seven pushed one at a time produced seven. The release now asks GitHub
  whether a run exists for each tag, and exits non-zero naming the tags and how to
  re-trigger them when any is unaccounted for.

  A tag whose run cannot be *checked* — `gh` missing, unauthenticated, rate-limited, or
  unparseable output — counts as **unconfirmed**, not as fine. Reporting success because
  the check itself could not run would rebuild the same defect one level down.
- fix: **a transient push failure no longer aborts a release half-done.** Each tag push is
  retried before giving up. Observed live: a release crashed twice with
  `sign_and_send_pubkey: ... communication with agent failed`, and the identical push
  succeeded minutes later with nothing changed — leaving the version-bump commit pushed
  and no tags, which is exactly the state that tempts a manual batch push (see above). A
  push that never succeeds still fails loudly rather than being swallowed.
- refactor: removed `Vcs.pushTags`, a wrapper that called `pushTagsAndConfirm` and then
  `|> ignore`d the list of unconfirmed tags — re-arming, one call away, exactly the
  silent-missing-trigger failure the confirmation was added to catch. It had no callers.
- docs: `Api.isPublished` and `Api.isPublishedViaFlatContainer` no longer claim to serve
  the post-push availability poll. That poll consumes the three-valued `FeedPresence`
  directly, precisely so `FeedUnknown` behaves like "published" instead of like "absent";
  both two-valued views are now marked as such, with `checkFeedPresence` named as the
  one to reach for.

## 0.14.0-alpha.2 - 2026-08-05

- fix: an orphan tag no longer wedges a package's releases forever. A release was treated as finished the moment its tag existed — but a tag is a promise to publish, not the publication. When the tag was created and the publish never landed on NuGet (a CI failure after tagging, or a tag that was never pushed), the tag sat at HEAD, so no source change could ever appear "since" it: every subsequent run printed `Skipping <pkg>: no changes since <tag>` then `No packages to release`, and that version could never be published. Re-running never recovered. "Finished" now means the tag exists **and** its package is actually on the feed: when the newest tag's version is definitely absent from the feed and there are no source changes since it, the release is resumed and finished at **that same version** — in place, with the existing tag left exactly where it is (never deleted, never re-created) and no re-bump or changelog re-roll. A newest tag whose package *is* published still skips exactly as before.
- feat: package publication is now a **three-valued** question — `OnFeed` / `NotOnFeed` / `FeedUnknown` — decided in one place (`Api.checkFeedPresence`) and shared by both the post-push availability poll and orphan-tag detection. The old boolean collapsed "the feed says this version does not exist" together with "we could not reach the feed", which is precisely the distinction a fail-safe needs. Only a definite `NotOnFeed` may drive a re-publish: a 404 for the package id, or a 200 whose `versions` array does not list the version. Every way of failing to get an answer — timeout, DNS failure, 5xx, auth failure, or an unreadable response body — is `FeedUnknown` and behaves exactly like "published", so an outage can never cause a spurious re-release. The `dotnet restore` probe now acts purely as a monotone upgrade: it can raise a verdict to `OnFeed` (rescuing a package published only to a private feed) but can never lower one.
- fix: a **published** package whose DLL cannot be read is no longer at risk of being re-released. Deciding "is this version published?" by extracting its API conflates two unrelated things: the API extractor reports `AbsentOnFeed` both when a package is genuinely unpublished *and* when it is published but no assembly can be located inside the `.nupkg` — which is the case for any MSBuild-only or content-only package (`RefStamp`, released from this repo, ships only `build/`, and the extractor really does answer `AbsentOnFeed` for its published newest version). Orphan detection now asks the feed directly and never consults the API extractor, so package internals cannot influence a release decision.

## 0.14.0-alpha.1 - 2026-08-04

- fix: diff the CLI grammar for PackAsTool packages so a breaking tool change cannot ship as a patch


## 0.13.0-alpha.20 - 2026-07-23

- fix: isCommitPushed revset direction (was a false positive for any commit atop pushed main)
- chore(deps): update dev-tools and external dependencies


## 0.13.0-alpha.19 - 2026-07-23

- feat: auto-first-release registered packages under the default (Auto) command
- fix: first-release version read tolerates a missing/unreadable fsproj
- deps: migrate to CommandTree 0.8.0


## 0.13.0-alpha.18 - 2026-07-23

- feat: grammar-aware versioning for CommandTree consumers. The version bump now also diffs a package's **realized CLI grammar** — the parse contract of its command tree: command names, positional arguments (name-order, optionality, list-ness, value type) and flags (long/short names, value arity) — and folds the result into the bump, taking the stronger of the grammar and API-signature verdicts. This closes a blind spot in the assembly-signature diff: a `[<Cmd(Name = "diff-api")>]` command rename, a `[<CmdFlag(Name = ...)>]` flag rename, a removed command/flag, a flag arity change (e.g. nullary → value, or required → inline-only), or a required-argument addition all keep the DU's type signature byte-identical yet break every old CLI invocation — previously under-bumped as a patch, now correctly a **major** break. Additive-only grammar changes (a new command, a new flag, a new optional/list argument, a required→optional relaxation) bump minor. The grammar is recovered structurally from the built assembly under `MetadataLoadContext` (metadata-only, mirroring CommandTree's own `buildUnionTree`), so no consumer code runs; non-CommandTree packages and any unreadable/ambiguous case fall back to the API diff unchanged. `check-api` surfaces grammar breaks too.
- feat: `release` no longer needs a hand-written `## Unreleased` entry. When a changed package's `## Unreleased` section is empty or missing, the release now **derives** it from the commit descriptions since that package's last tag: each commit's summary line becomes a bullet, grouped by conventional-commit prefix (breaking `!` first, then `feat`, `fix`, the remaining types, then un-prefixed commits), with the tool's own `Bump versions:` commits dropped and duplicates removed. A hand-authored `## Unreleased` is **never** clobbered — derivation only fills an empty section. Multi-line jj descriptions contribute just their summary line so the changelog stays readable; commits are attributed per package by path (own source + bundled-dependency dirs). A new `release --check` mode (wired into `mise run ci`) validates, without building or tagging, that every changed package has an authored-or-derivable entry, so an unnotable change is caught at PR time instead of aborting the release.
- fix: analyzer packages are now API-diffed instead of being mis-reported as orphan tags. The previous-release assembly resolver only looked under `lib/<tfm>/` (libraries) and `tools/<tfm>/any/` (dotnet tools). An FSharp.Analyzers.SDK analyzer package (`IncludeBuildOutput=false`, `DevelopmentDependency=true`) ships its assembly under `analyzers/dotnet/fs/<id>.dll` with **no** `lib/` folder, so the resolver never found the DLL, `extractFromNuGetCache` returned `None`, and after a successful restore that yielded nothing readable the prior release was classified `AbsentOnFeed` — a false "orphan tag" that meant every analyzer package (e.g. all of CommandTree.Analyzers' published alphas) was silently never diffed. The resolver now also searches `analyzers/**` (covering the `dotnet/fs` and `dotnet/cs` conventions and any TFM nesting), so an analyzer package's API is extracted and compared like any library. Genuinely-absent packages still classify `AbsentOnFeed` (real orphans are not masked), and `lib/`/`tools/` resolution is unchanged.
- change: `release --publish` now packs with `-p:ReleaseBuild=true`. Local-publish is the release pipeline running on a dev machine — it owns the clean semver it just computed, and the explicit flag is what the RefStamp guard honors; without it, a RefStamp-guarded repo would refuse the release-shaped version.

## 0.13.0-alpha.17 - 2026-07-15

- fix: the API differ now identifies a type by its **assembly name + full name**, not its short name, so a public member whose parameter/return/property type keeps the same short name but **moves to a different assembly** is correctly detected as a **breaking change**. Previously such a move was invisible — the two types rendered identically (e.g. a `RouteStore` parameter moving from `TestPrune.Core` to a package's own `Falco.RouteStore` both printed as `RouteStore`) — so the differ saw no change and computed a **minor** bump for what is actually a **major** break (a consumer passing the old type no longer compiles). **This can change the computed bump level for consumers:** an assembly-move break that previously released as minor/patch will now correctly release as major. The identity uses the assembly *name* only, never its *version*, so a routine dependency version bump is not mistaken for a breaking change. The rendered signatures (shown by `extract-api` / `check-api` and in release diff output) are now assembly-qualified, e.g. `System.String [System.Private.CoreLib]`.
- chore(deps): bump `System.Reflection.MetadataLoadContext` 10.0.8 → 10.0.9.

## 0.13.0-alpha.16 - 2026-06-17

- chore: the "waiting for CI" output during `release` now reads unmistakably as an expected wait rather than a hang. The entry messages spell out what is happening and how long it takes — "Waiting for CI on the version-bump commit to pass before pushing the tag (expected, ~1-2 min)..." (and the analogous "...on the release commit...before releasing..." on the `--push` / precondition path) — and each interim poll line is now phrased as progress ("...still waiting for CI to start (this is expected — not a hang)", "...CI still running (N/M runs complete — expected, not a hang)") instead of a bare repeated "Waiting for CI...". No behavior change; the tool still polls the bump/release commit's CI before pushing the tag.

## 0.13.0-alpha.15 - 2026-06-16

- feat: `--push` flag for `release`/`alpha`/`beta`/`rc`/`stable`. When the release commit isn't on the remote yet, `--push` pushes it and waits for its CI before proceeding. Off by default (auto-pushing to a branch-protected / PR-gated `main` is unsafe to do implicitly); the default behaviour is to fail fast and tell you to push.
- fix: `release` now **fails fast** when the release commit isn't pushed, *before* the expensive build / coverage reconciliation, with an actionable message ("the release commit isn't on the remote … push it, or pass `--push`"). Previously the tool ran the full local CI / `coverageratchet loosen-from-ci` first and only then failed — and worse, mislabelled the never-pushed commit as "CI failed for non-coverage reasons". A missing CI run (commit not pushed) is now reported as a push precondition, kept strictly distinct from a CI run that genuinely *failed* (which still errors and names the failing run's URL). A commit that *is* pushed but whose CI is still running is waited on as before.
- fix: `release --only <pkg>` on a multi-package repo now resolves the selected package's CHANGELOG from its own project directory, not the repo root. Previously `--only` narrowed the in-memory package list *before* the "single-package repo (root CHANGELOG) vs. multi-package repo (per-project CHANGELOG)" decision was taken, so scoping a monorepo down to one package made the tool mis-detect it as a single-package repo and abort with "CHANGELOG.md not found" (or validate the wrong file). `--only` now affects only the set of packages released; the repo's structural package set — which also drives separately-released dependency-boundary detection — is left intact.
- chore: the uncommitted-changes error now nudges jj users to `describe` `@` ("Commit (or, in jj, describe `@`) the working copy before releasing").

- refactor: `Shell.CommandResult.Failure` now carries the process exit code (`Failure of string * exitCode: int`), unifying it with `CoverageRatchet.Shell`'s shape so the two tools' Shell modules no longer diverge. No behavioral change today — every current match site reads only the message — but the exit code is now available, so a process that exits 1 ("nothing to do") can be told apart from one that exits 128 (e.g. a git/jj auth failure) without a future breaking change. `run` populates it from `Process.ExitCode`.

## 0.13.0-alpha.13 - 2026-06-12

- fix: the uncommitted-changes check (which guards `release`) now uses `jj diff --summary` emptiness instead of matching the English `jj status` banner ("The working copy is clean" / "...has no changes"). The check is now locale-independent and won't break if jj reworks its status wording. `getCiStatus`'s clean-working-copy parent fallback uses the same check, so it benefits too.
- fix: `release` now pushes the version-bump commit (`jj git push`) **before** creating any tag, and the resume path re-pushes main (idempotently) before tagging. Previously tags were created at local `main` and only then was the commit pushed; if that push failed, an orphan local tag pointed at a commit that never reached the remote, and the resume logic — which keys off "no tag at the fsproj version" — treated the wedged release as already done and never recovered it. Pushing main first closes that partial-failure window: a failed push leaves no tag, so the next run resumes cleanly.
- fix: `discover`/`findPackableProjects` no longer counts executable example apps as release candidates. A project with `<OutputType>Exe</OutputType>` but no `<PackAsTool>true</PackAsTool>` is now treated as a runnable example (not a NuGet package) and excluded; real dotnet tools (`Exe` + `PackAsTool`) and libraries with a `<PackageId>` are still kept. Previously any non-test fsproj with a `<PackageId>` was packable, so an example exe showed up as a phantom candidate. **Behavior change for `discover` consumers:** repos that worked around this with a `semantic-tagger.json` are unaffected; repos with an exe example and no config will stop seeing the phantom candidate (the intended fix) — a single-package repo that previously reported "multiple packable fsprojs" may now resolve cleanly.
- deps: bump CommandTree 0.6.2 -> 0.6.3.

## 0.13.0-alpha.12 - 2026-06-11

- fix: the post-push NuGet availability poll now checks the nuget.org flat-container `index.json` first, falling back to the `dotnet restore` probe only when the flat container hasn't indexed the version yet. The flat container is the fastest-updating publish surface (it's where `restore` downloads the `.nupkg` from), so a just-pushed release shows there well before the registration index that a restore resolves against. Previously the poll only ran a restore, which repeatedly timed out ("Timed out waiting for `<Pkg>` `<ver>` on NuGet") while the package was already live on the CDN and downloadable — a misleading warning that forced manual verification. Private feeds are unaffected: the flat-container check can't see a private-only package, so the poll falls through to the restore probe, which still honours the repo `nuget.config`. The poll still never changes the exit code, and `--skip-nuget-wait` is unchanged.

## 0.13.0-alpha.11 - 2026-06-10

- fix: `release` Auto now auto-recovers from an orphan tag (tag exists but the package never reached NuGet). The previous-release fetch is classified — package absent on the feed (NU1101/NU1102) vs transient fetch error — and absent orphans are skipped with a warning, computing the bump against the most recent *published* prior. Transient/network errors still abort (never guess a bump). If every prior tag is orphaned, the release bumps conservatively (NoChange, like the rebundle path) since no consumer ever received those versions.
- fix: `release` now works from a jj secondary workspace — `resolveGitDir` follows the `.jj/repo` pointer file to the real git store, so the tag push and `gh` CI queries get a valid `GIT_DIR` outside the default checkout (was: exit 134 `fatal: not a git repository` after the bump commit had already been pushed).

## 0.13.0-alpha.10 - 2026-06-09

- fix: dependency-aware rebundle now fires only for bundled references (PackAsTool or non-published helpers), not separately-published NuGet dependencies. A library's transitive `<ProjectReference>` closure is now pruned at every reference that is itself a separately-released package (configured in `semantic-tagger.json`): such a reference is consumed as a NuGet `<dependency>` rather than physically bundled, so a change to its source no longer triggers a pointless byte-identical republish of the library. A `PackAsTool` package still bundles its entire closure and rebundles on any transitive change; a non-published helper project is still bundled (and recursed through). Previously every transitive reference triggered a rebundle, over-republishing libraries whenever a separately-published dependency's source changed.

## 0.13.0-alpha.9 - 2026-06-09

- feat: dependency-aware version bump. A package's change-detection now also considers its transitive `<ProjectReference>` closure (auto-derived from the fsproj — no config field). A bundling package (e.g. a `PackAsTool` CLI that physically ships its referenced DLLs) is now re-released ("rebundle" bump) when a bundled dependency's source changes since its last tag, even if the package's own source is unchanged. A rebundle is a `NoChange`-style bump that skips API extraction (a bundled tool/exe has no meaningful public API) and, when the package's own `## Unreleased` section is missing or empty, auto-inserts a `- chore: rebuild to bundle updated dependencies` changelog entry. Normal own-source bumps keep the strict changelog validation and API-diff behavior unchanged.

## 0.13.0-alpha.8 - 2026-06-03

- feat: `release`/`alpha`/`beta`/`rc`/`stable` now **resume a bumped-but-untagged release** on re-run. If a package's fsproj `<Version>` is ahead of its latest tag and no tag exists at that version (e.g. a prior run bumped the version and rolled the changelog but the tag push failed because CI flaked), the tool detects the in-progress release, verifies the commit's CI is green, and pushes the missing tag — instead of reporting "No packages to release". Decided off desired end-state (version vs tag), not work-remaining, so a mid-release failure self-heals on the next run.
- feat: add `--only <names>` to `release`/`alpha`/`beta`/`rc`/`stable` (and `--dry-run`) to scope a run to specific package(s) by name (comma-separated; names match the `name` field in `semantic-tagger.json`). When omitted, all packages are processed as before. Scoped runs only consider the selected packages for version computation and tagging; the rest are out of scope entirely. An unknown name aborts with a clear error listing the valid names instead of silently no-opping.
- chore: bump CommandTree 0.6.1 -> 0.6.2 (revision-stamping target fix; no behavior change).

## 0.13.0-alpha.7 - 2026-06-02

- feat: after pushing tags in the default PushTags mode, `release`/`alpha`/`beta`/`rc`/`stable` now poll NuGet until each newly-released package version is restorable (indexed) before exiting, so the command only returns once the release is actually live. The poll never changes the exit code — tags are already pushed, so a timeout prints a warning and still exits 0. Pass `--skip-nuget-wait` to exit immediately after pushing tags instead.
- feat: add a `--version` flag that prints the installed tool version.
- fix: invalid CLI arguments now print a readable error message instead of the raw parser output.
- chore: bump CommandTree 0.5.1 → 0.6.1.

## 0.13.0-alpha.6 - 2026-05-28

- chore: bump CommandTree 0.5.0 → 0.5.1.

## 0.13.0-alpha.5 - 2026-05-28

- fix: `release` no longer crashes when diffing against a previously-published package whose public API references external dependencies (e.g. `Falco`). The prior release's assembly is loaded from the NuGet cache lib dir, which has no co-located `.deps.json`, so transitive dependency assemblies were never added to the `MetadataLoadContext` resolver and reading any dependency-referencing type threw `FileNotFoundException`. The resolver now walks the package's `.nuspec` dependency graph to resolve those lib dirs, and assembly extraction degrades to "couldn't read the previous API" instead of crashing.

## 0.13.0-alpha.4 - 2026-05-27

- deps: bump Microsoft.SourceLink.GitHub 10.0.201 -> 10.0.300, System.Reflection.MetadataLoadContext 10.0.5 -> 10.0.8

## 0.13.0-alpha.3 - 2026-05-26

- fix: `release` no longer ships a breaking change as a patch when the previous release's package isn't in the local NuGet cache. It now downloads the prior package to read its API (honoring the repo's `nuget.config` via `--configfile`), and if the previous API still can't be obtained it aborts loudly instead of silently assuming "no change".

## 0.13.0-alpha.2 - 2026-05-04

- fix: `--publish` (LocalPublish) mode no longer creates jj tags that are never pushed — tags are now only created in PushTags mode, preventing "no changes since <unpushed-tag>" false-skips on subsequent runs

## 0.13.0-alpha.1 - 2026-04-27

- feat: subcommand `--help` now emits per-command details (e.g. `fssemantictagger release --help` explains what `release`/`alpha`/`beta`/`rc`/`stable` do and what `--dry-run` / `--publish` mean)
- feat: top-level `--help` documents the `semantic-tagger.json` schema and shows examples
- feat: accept `-h` and `help` as aliases for `--help`

## 0.12.0-alpha.5 - 2026-04-24

- feat: `--dry-run` flag on `release`/`alpha`/`beta`/`rc`/`stable` previews version bumps without modifying files, creating tags, or running the clean-working-copy and CI checks. Missing or empty `## Unreleased` sections report as warnings instead of aborting.
- **Breaking:** CLI flags are now named (`--publish`, `--dry-run`) rather than positional booleans. Callers passing `release true` must switch to `release --publish`.
- fix: print error message when `coverageratchet loosen-from-ci` fails instead of silently exiting with code 1
- fix: `Shell.run` now falls back to stdout when stderr is empty on failure, so diagnostic messages from tools that write to stdout are not lost

## 0.12.0-alpha.4 - 2026-04-22

- feat: promote `## Unreleased` section to `## <version> - YYYY-MM-DD` on release, inserting a fresh empty `## Unreleased` above it. Single-package repos use repo-root `CHANGELOG.md`; multi-package repos use `CHANGELOG.md` next to each fsproj (and each `fsProjsSharingSameTag`). Release aborts fail-fast (exit 1, no writes) if any required CHANGELOG.md is missing, has no `## Unreleased` section, or the section is empty.
- **Breaking:** `Config.ToolConfig` gains a `RootDir: string` field (populated by `Config.load`). Callers constructing the record directly must supply it.

## 0.12.0-alpha.3 - 2026-04-20

- fix: `hasChangesSinceTag` always returned true — `jj diff --stat` outputs summary text even for zero changes; use `--summary` instead (empty when no changes, compact file list otherwise)

## 0.12.0-alpha.2 - 2026-04-15

- feat: idempotent release — detect already-bumped fsproj versions on retry, skip commit/push, resume from CI polling
- feat: return exit code 1 on post-push CI failure/timeout (was incorrectly returning 0)
- feat: bump CI polling timeout from 10 to 15 minutes
- refactor: extract `waitForCiAndPushTags` and `packLocally` helpers
- refactor: add `BumpDecision` type (`NeedsBump`/`AlreadyBumped`) and `readFsprojVersion` function
- refactor: share compiled `versionElementRegex` between read/update functions
- fix: trivially-true test assertion in CI failure test

## 0.12.0-alpha.1

- refactor: type-driven design — add `RunStatus`/`RunConclusion` DUs (replacing raw strings in `CiRunInfo`), `ApiChange` uses non-empty list pattern `head * rest`, `Version.tryParse` returns `Result` instead of throwing, `Config.load`/`discover` return `Result` instead of throwing, `HasPreviousRelease` drops redundant `tag` field
- fix: `withJjGitDir` now uses `resolveGitDir` with absolute paths and `.git` pre-check (matching CoverageRatchet fix)
- chore: bump CommandTree dependency to 0.4.0

## 0.10.0-alpha.1

- fix: bump CommandTree to 0.3.5, restore ReleaseOptions record (record-typed args with defaults now supported)

## 0.9.0-alpha.1

- feat: integrate `loosen-from-ci` into release workflow — automatically loosens coverage thresholds from CI before version bumps
- fix: loosen FsSemanticTagger Release.fs thresholds with per-platform entries
- style: format ReleaseTests.fs with Fantomas
- chore: update NuGet dependencies

## 0.8.0-alpha.4

- feat: wait for CI on version bump commit before pushing tags
- fix: lower Release.fs line coverage threshold to 93%

## 0.8.0-alpha.3

- refactor: remove dead `tagLastCommit`, extract TFM list, simplify reserved version check
- fix: push tags individually after main to trigger GitHub Actions
- fix: lower Vcs.fs Linux branch coverage threshold
