/// Which workspaces may go, why each other one stays, and the removal itself.
module JjWorkspaceTidy.Tidy

open System
open System.IO
open JjWorkspaceTidy.Jj

/// Files on disk that no commit holds. Deleting the directory would lose them.
[<RequireQualifiedAccess>]
type UntrackedEntry =
    | File of path: string
    /// A directory in which nothing is tracked, and how many files it has.
    | Directory of path: string * files: int

    member this.Files =
        match this with
        | File _ -> 1
        | Directory(_, files) -> files

/// Why a workspace stays.
[<RequireQualifiedAccess>]
type KeepReason =
    | DefaultWorkspace
    /// Its directory holds the repository itself, which every other workspace reads.
    | HoldsRepository
    /// The tool was started inside it.
    | StartedFromInside
    | DirectoryMissing of root: string
    | ContainsWorkspace of name: string
    /// `trunk()` is the root commit, so nothing can be shown to have landed.
    | NoTrunk
    | TrunkAheadOfDefault of commits: int
    | TrunkUnreadable of error: string
    | SnapshotFailed of error: string
    /// jj has another commit on record for this workspace than its directory gives, so
    /// the directory belongs to something else.
    | DirectoryIsNotIt of root: string
    | RecentlyActive of idle: TimeSpan * threshold: TimeSpan
    | Unlanded of commits: int
    | UntrackedFiles of UntrackedEntry list
    | Unreadable of error: string

[<RequireQualifiedAccess>]
type Verdict =
    | Keep of KeepReason
    /// May go. `losing` is what `--force` allows to be deleted with it.
    | Remove of losing: UntrackedEntry list

/// What to do about untracked files.
type UntrackedPolicy =
    | KeepWorkspace
    | DeleteThem

type Options =
    {
        Untracked: UntrackedPolicy
        IdleThreshold: TimeSpan
        /// When the run started: idleness is counted up to here.
        Now: DateTimeOffset
    }

type Judged =
    {
        Workspace: Workspace
        Verdict: Verdict
    }

/// The untracked entries under `root`: every file on disk that is not in `tracked`,
/// with a wholly untracked directory folded into one entry. Links are never followed.
let untrackedEntries (root: string) (tracked: Set<string>) : UntrackedEntry list =
    let relative (entry: FileSystemInfo) =
        Path.GetRelativePath(root, entry.FullName).Replace(Path.DirectorySeparatorChar, '/')

    let trackedDirectories =
        tracked
        |> Seq.collect (fun path ->
            path
            |> Seq.indexed
            |> Seq.filter (fun (_, character) -> character = '/')
            |> Seq.map (fun (index, _) -> path.Substring(0, index)))
        |> Set.ofSeq

    let isLink (entry: FileSystemInfo) = not (isNull entry.LinkTarget)

    let rec countFiles (directory: DirectoryInfo) : int =
        directory.EnumerateFileSystemInfos()
        |> Seq.sumBy (function
            | :? DirectoryInfo as child when not (isLink child) -> countFiles child
            | _ -> 1)

    let rec entriesOf (directory: DirectoryInfo) : UntrackedEntry list =
        directory.EnumerateFileSystemInfos()
        |> Seq.sortBy _.Name
        |> Seq.collect (fun entry ->
            let path = relative entry

            match entry with
            // jj's own directory, and the `.git` file of a colocated workspace, which only
            // points at the repository. A `.git` directory is a repository, and counts.
            | :? DirectoryInfo when path = ".jj" -> []
            | :? FileInfo when path = ".git" -> []
            | :? DirectoryInfo as child when not (isLink child) ->
                if trackedDirectories.Contains path then
                    entriesOf child
                else
                    match countFiles child with
                    | 0 -> []
                    | files -> [ UntrackedEntry.Directory(path, files) ]
            | _ when tracked.Contains path -> []
            | _ -> [ UntrackedEntry.File path ])
        |> List.ofSeq

    entriesOf (DirectoryInfo root)

let private readUntracked (root: string) : Result<UntrackedEntry list, string> =
    trackedFiles root
    |> Result.bind (fun tracked ->
        try
            Ok(untrackedEntries root tracked)
        with
        | :? IOException as unreadable -> Error unreadable.Message
        | :? UnauthorizedAccessException as unreadable -> Error unreadable.Message)

let private keepWhen (condition: bool) (reason: KeepReason) : Result<unit, KeepReason> =
    if condition then Error reason else Ok()

let private isWithin (outer: string) (path: string) : bool =
    let outer = Path.TrimEndingDirectorySeparator outer

    path = outer
    || path.StartsWith(outer + string Path.DirectorySeparatorChar, StringComparison.Ordinal)

/// What the repository as a whole says about removing anything from it.
let private trunkIsUsable (repository: string) : Result<unit, KeepReason> =
    let unreadable result =
        Result.mapError KeepReason.TrunkUnreadable result

    trunkIsRoot repository
    |> unreadable
    |> Result.bind (fun isRoot -> keepWhen isRoot KeepReason.NoTrunk)
    |> Result.bind (fun () -> trunkAheadOfDefault repository |> unreadable)
    |> Result.bind (fun ahead -> keepWhen (ahead > 0) (KeepReason.TrunkAheadOfDefault ahead))

/// What can be told about a workspace without running anything in it.
let private mayBeProbed (start: string) (all: Workspace list) (workspace: Workspace) : Result<unit, KeepReason> =
    let inside =
        all
        |> List.tryFind (fun other -> other.Name <> workspace.Name && isWithin workspace.Root other.Root)

    if workspace.Name = "default" then
        Error KeepReason.DefaultWorkspace
    elif Directory.Exists(Path.Combine(workspace.Root, ".jj", "repo")) then
        Error KeepReason.HoldsRepository
    elif not (Directory.Exists(Path.Combine(workspace.Root, ".jj"))) then
        Error(KeepReason.DirectoryMissing workspace.Root)
    elif workspace.Root = start then
        Error KeepReason.StartedFromInside
    else
        match inside with
        | Some other -> Error(KeepReason.ContainsWorkspace other.Name)
        | None -> Ok()

/// Snapshot the workspace, then judge what the snapshot left. The snapshot comes first
/// because only then is `@` what is on disk: an edit jj had not seen becomes part of
/// `@`, and `@` is then no longer behind trunk.
let private probe
    (options: Options)
    (repository: string)
    (workspace: Workspace)
    : Result<UntrackedEntry list, KeepReason> =
    let unreadable result =
        Result.mapError KeepReason.Unreadable result

    snapshot workspace.Root
    |> Result.mapError KeepReason.SnapshotFailed
    |> Result.bind (fun head ->
        workspaces repository
        |> unreadable
        |> Result.bind (fun recorded ->
            let isIt =
                recorded
                |> List.exists (fun now -> now.Name = workspace.Name && now.Head = head.Id)

            keepWhen (not isIt) (KeepReason.DirectoryIsNotIt workspace.Root))
        |> Result.bind (fun () -> unlanded repository head.Id |> unreadable)
        |> Result.bind (fun commits -> keepWhen (commits > 0) (KeepReason.Unlanded commits))
        |> Result.bind (fun () ->
            let idle = options.Now - head.CommittedAt
            keepWhen (idle < options.IdleThreshold) (KeepReason.RecentlyActive(idle, options.IdleThreshold))))
    |> Result.bind (fun () -> readUntracked workspace.Root |> unreadable)
    |> Result.bind (fun untracked ->
        match untracked, options.Untracked with
        | _ :: _, KeepWorkspace -> Error(KeepReason.UntrackedFiles untracked)
        | _, (KeepWorkspace | DeleteThem) -> Ok untracked)

/// A repository's workspaces, read and ready to be judged one at a time.
type Repository =
    private
        {
            Options: Options
            /// The root of the workspace the tool was started in. It is never removed, so
            /// jj can be run in it throughout.
            Directory: string
            Workspaces: Workspace list
        }

/// Read the repository `directory` lies in.
let openRepository (options: Options) (directory: string) : Result<Repository, string> =
    workspaceRoot directory
    |> Result.bind (fun start ->
        workspaces start
        |> Result.map (fun all ->
            {
                Options = options
                Directory = start
                Workspaces = all
            }))

/// Judge one workspace from what is true now. The listing and the removal both decide
/// by this, and by nothing else.
let private judge (repository: Repository) (workspace: Workspace) : Judged =
    let verdict =
        mayBeProbed repository.Directory repository.Workspaces workspace
        |> Result.bind (fun () -> trunkIsUsable repository.Directory)
        |> Result.bind (fun () -> probe repository.Options repository.Directory workspace)

    {
        Workspace = workspace
        Verdict =
            match verdict with
            | Ok losing -> Verdict.Remove losing
            | Error reason -> Verdict.Keep reason
    }

/// Every workspace with its verdict. Nothing is removed.
let survey (repository: Repository) : Judged seq =
    repository.Workspaces |> Seq.map (judge repository)

[<RequireQualifiedAccess>]
type Outcome =
    | Kept of KeepReason
    | Removed of lost: UntrackedEntry list
    /// jj would not forget it, or its directory could not be deleted whole.
    | Failed of error: string

type Tidied =
    {
        Workspace: Workspace
        Outcome: Outcome
    }

/// Forget, then delete: a deletion that stops half-way then leaves a plain directory,
/// where the other order would leave a workspace whose files look deleted by hand.
let private remove (repository: Repository) (workspace: Workspace) : Result<unit, string> =
    forget repository.Directory workspace
    |> Result.bind (fun () ->
        let leftBehind (error: exn) =
            Error $"jj has forgotten it, but %s{workspace.Root} is not fully deleted: %s{error.Message}"

        try
            Directory.Delete(workspace.Root, true)
            Ok()
        with
        | :? IOException as error -> leftBehind error
        | :? UnauthorizedAccessException as error -> leftBehind error)

/// Judge every workspace and remove, straight after its own verdict, each that may go.
let tidy (repository: Repository) : Tidied seq =
    repository.Workspaces
    |> Seq.map (fun workspace ->
        {
            Workspace = workspace
            Outcome =
                match (judge repository workspace).Verdict with
                | Verdict.Keep reason -> Outcome.Kept reason
                | Verdict.Remove losing ->
                    match remove repository workspace with
                    | Ok() -> Outcome.Removed losing
                    | Error error -> Outcome.Failed error
        })
