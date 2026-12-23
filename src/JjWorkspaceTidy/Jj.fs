/// The jj boundary: runs `jj` and parses what it prints into types.
module JjWorkspaceTidy.Jj

open System
open System.Diagnostics
open System.IO
open System.Text.Json
open System.Threading.Tasks

/// How long one jj command may take before it is killed and counted as failed.
let private timeout = TimeSpan.FromMinutes 2.0

/// Run jj with `arguments` in `workingDirectory`. Error carries jj's own message.
let private run (workingDirectory: string) (arguments: string list) : Result<string, string> =
    let startInfo = ProcessStartInfo("jj", arguments)
    startInfo.WorkingDirectory <- workingDirectory
    startInfo.RedirectStandardOutput <- true
    startInfo.RedirectStandardError <- true
    startInfo.StandardOutputEncoding <- Text.UTF8Encoding false
    startInfo.UseShellExecute <- false
    startInfo.CreateNoWindow <- true

    let command = String.concat " " arguments

    try
        use jj = Process.Start startInfo
        let stdout = jj.StandardOutput.ReadToEndAsync()
        let stderr = jj.StandardError.ReadToEndAsync()

        if not (jj.WaitForExit timeout) then
            jj.Kill true
            Error $"jj %s{command} did not finish in %g{timeout.TotalSeconds} seconds"
        else
            Task.WaitAll(stdout, stderr)

            if jj.ExitCode = 0 then
                Ok stdout.Result
            else
                Error(stderr.Result.Trim())
    with :? ComponentModel.Win32Exception as notStarted ->
        Error $"could not start jj in %s{workingDirectory}: %s{notStarted.Message}"

/// Read recorded state only: no working copy is snapshotted.
let private query (directory: string) (arguments: string list) : Result<string, string> =
    run directory ([ "--ignore-working-copy"; "--color=never" ] @ arguments)

let private lines (output: string) : string list =
    output.Split('\n', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray

/// A commit as jj names it in full, so it is safe to put in a revset.
type CommitId = CommitId of string

type Commit =
    {
        Id: CommitId
        CommittedAt: DateTimeOffset
    }

/// A workspace as the repository records it.
type Workspace =
    {
        Name: string
        /// Where jj recorded it. Nothing says the directory is still there.
        Root: string
        Head: CommitId
    }

let private parseId (commit: JsonElement) : CommitId =
    CommitId(commit.GetProperty("commit_id").GetString())

let private parseWorkspace (line: string) : Workspace =
    use document = JsonDocument.Parse line
    let workspace = document.RootElement[0]

    {
        Name = workspace.GetProperty("name").GetString()
        Root = document.RootElement[1].GetString()
        Head = parseId (workspace.GetProperty "target")
    }

let private parseCommit (json: string) : Commit =
    use document = JsonDocument.Parse json

    {
        Id = parseId document.RootElement
        CommittedAt = document.RootElement.GetProperty("committer").GetProperty("timestamp").GetDateTimeOffset()
    }

/// The root of the workspace `directory` lies in.
let workspaceRoot (directory: string) : Result<string, string> =
    query directory [ "workspace"; "root" ] |> Result.map _.TrimEnd('\r', '\n')

/// Every workspace the repository of `directory` has registered.
let workspaces (directory: string) : Result<Workspace list, string> =
    query
        directory
        [
            "workspace"
            "list"
            "-T"
            """"[" ++ json(self) ++ "," ++ json(root) ++ "]\n" """
        ]
    |> Result.map (lines >> List.map parseWorkspace)

/// Run a jj command inside the workspace at `root`, which makes `@` equal to what is
/// on disk, and read the `@` that leaves. Fails on a stale working copy, among others.
let snapshot (root: string) : Result<Commit, string> =
    run root [ "status"; "--color=never" ]
    |> Result.bind (fun _ -> query root [ "log"; "--no-graph"; "-r"; "@"; "-T"; "json(self)" ])
    |> Result.map parseCommit

let private count (directory: string) (revset: string) : Result<int, string> =
    query directory [ "log"; "--no-graph"; "-r"; revset; "-T"; "commit_id ++ \"\\n\"" ]
    |> Result.map (lines >> List.length)

/// Whether `trunk()` resolves to the root commit, as it does in a repository with no
/// trunk bookmark. Every commit would then look unmerged.
let trunkIsRoot (directory: string) : Result<bool, string> =
    count directory "trunk() & root()" |> Result.map (fun commits -> commits > 0)

/// How many commits of `trunk()` the default workspace's `@` does not descend from.
let trunkAheadOfDefault (directory: string) : Result<int, string> =
    count directory "::trunk() ~ ::default@"

/// How many commits with content `head` has that trunk does not.
let unlanded (directory: string) (CommitId head) : Result<int, string> =
    count directory $"::%s{head} ~ ::trunk() ~ empty()"

/// The files the commit `@` of the workspace at `root` holds, relative to `root`.
let trackedFiles (root: string) : Result<Set<string>, string> =
    query root [ "file"; "list"; "-r"; "@"; "-T"; "path ++ \"\\0\"" ]
    |> Result.map (fun output -> output.Split('\000', StringSplitOptions.RemoveEmptyEntries) |> Set.ofArray)

/// Make the repository of `directory` stop tracking `workspace`. The files stay on disk.
let forget (directory: string) (workspace: Workspace) : Result<unit, string> =
    query directory [ "workspace"; "forget"; "--"; workspace.Name ]
    |> Result.map ignore
