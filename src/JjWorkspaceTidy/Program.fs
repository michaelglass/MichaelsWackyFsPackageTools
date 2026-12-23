module JjWorkspaceTidy.Program

open System
open System.IO
open JjWorkspaceTidy.Tidy

let private helpText =
    """Usage: jj-workspace-tidy [options] [<repository>...]

Lists the jj workspaces of each repository, saying which can go and why each
other one stays. Without a <repository>, the one you are in.

Options:
  --apply             Remove the workspaces that can go. Without it, nothing is removed.
  --force             Let a workspace go although it has untracked files (ignored files
                      count), which are then deleted with it.
  --idle-minutes <n>  How long ago a workspace's commit must have been written
                      (default 60).
  --help              Show this help.

A workspace can go when, after a jj command run inside it has recorded what is on
disk, trunk() has every commit with content it has (`::@ ~ ::trunk() ~ empty()` is
empty), it is idle, and it has no untracked files. The default workspace never goes.

Exit codes:
  0  every repository was read, and every removal worked
  1  a repository could not be read, or a removal failed
  2  the arguments make no sense
"""

type Mode =
    | DryRun
    | Apply

type Command =
    | Help
    | Tidy of Mode * Options * directories: string list

let private defaults () : Options =
    {
        Untracked = KeepWorkspace
        IdleThreshold = TimeSpan.FromMinutes 60.0
        Now = DateTimeOffset.UtcNow
    }

/// Parse the command line; `current` is the directory used when none is given.
let parse (current: string) (argv: string list) : Result<Command, string> =
    let rec next mode (options: Options) directories arguments =
        match arguments with
        | [] ->
            match directories with
            | [] -> Ok(Tidy(mode, options, [ current ]))
            | given -> Ok(Tidy(mode, options, List.rev given))
        | ("--help" | "-h") :: _ -> Ok Help
        | "--apply" :: rest -> next Apply options directories rest
        | "--force" :: rest -> next mode { options with Untracked = DeleteThem } directories rest
        | [ "--idle-minutes" ] -> Error "--idle-minutes needs a number"
        | "--idle-minutes" :: value :: rest ->
            match UInt32.TryParse value with
            | true, minutes ->
                let threshold = TimeSpan.FromMinutes(float minutes)

                next
                    mode
                    { options with
                        IdleThreshold = threshold
                    }
                    directories
                    rest
            | false, _ -> Error $"--idle-minutes needs a whole number, not %s{value}"
        | option :: _ when option.StartsWith '-' -> Error $"unknown option %s{option}"
        | directory :: rest -> next mode options (directory :: directories) rest

    next DryRun (defaults ()) [] argv

let private countOf (count: int) (noun: string) : string =
    if count = 1 then $"1 %s{noun}" else $"%d{count} %s{noun}s"

let private commitsIn (count: int) : string = countOf count "commit"

let private filesIn (entries: UntrackedEntry list) : string =
    countOf (entries |> List.sumBy _.Files) "untracked file"

let private describeIdle (idle: TimeSpan) : string =
    if idle.TotalHours >= 1.0 then
        $"%.1f{idle.TotalHours} h"
    else
        $"%.0f{Math.Floor idle.TotalMinutes} min"

let describeKeep (reason: KeepReason) : string =
    match reason with
    | KeepReason.DefaultWorkspace -> "the default workspace"
    | KeepReason.HoldsRepository -> "its directory holds the repository"
    | KeepReason.StartedFromInside -> "you are in it"
    | KeepReason.DirectoryMissing root -> $"no workspace at %s{root}; if it is gone for good, `jj workspace forget` it"
    | KeepReason.ContainsWorkspace name -> $"workspace %s{name} is inside its directory"
    | KeepReason.NoTrunk ->
        "trunk() is the root commit, so nothing can be shown to be merged; push a trunk bookmark or set "
        + "revset-aliases.\"trunk()\""
    | KeepReason.TrunkAheadOfDefault commits ->
        $"trunk() is not an ancestor of the default workspace (%s{commitsIn commits} ahead); update that first"
    | KeepReason.TrunkUnreadable error -> $"could not compare trunk() with the default workspace: %s{error}"
    | KeepReason.SnapshotFailed error -> $"jj could not record what is on disk: %s{error}"
    | KeepReason.DirectoryIsNotIt root -> $"%s{root} is not this workspace's directory any more"
    | KeepReason.RecentlyActive(idle, threshold) ->
        $"active %s{describeIdle idle} ago, less than %s{describeIdle threshold}"
    | KeepReason.Unlanded commits -> $"%s{commitsIn commits} not in trunk()"
    | KeepReason.UntrackedFiles entries -> $"%s{filesIn entries} would be lost; --force deletes them"
    | KeepReason.Unreadable error -> $"could not read it: %s{error}"

let private printEntries (entries: UntrackedEntry list) : unit =
    for entry in entries do
        match entry with
        | UntrackedEntry.File path -> printfn "              %s" path
        | UntrackedEntry.Directory(path, files) -> printfn "              %s/ (%s)" path (countOf files "file")

let private printKept (name: string) (reason: KeepReason) : unit =
    printfn "  keep      %s: %s" name (describeKeep reason)

    match reason with
    | KeepReason.UntrackedFiles entries -> printEntries entries
    | _ -> ()

let private printGoing (verb: string) (name: string) (losing: UntrackedEntry list) : unit =
    match losing with
    | [] -> printfn "  %-9s %s" verb name
    | entries ->
        printfn "  %-9s %s, with %s" verb name (filesIn entries)
        printEntries entries

let private list (repository: Repository) : Result<unit, string> =
    let removable =
        survey repository
        |> Seq.sumBy (fun judged ->
            match judged.Verdict with
            | Verdict.Keep reason ->
                printKept judged.Workspace.Name reason
                0
            | Verdict.Remove losing ->
                printGoing "can go" judged.Workspace.Name losing
                1)

    printfn "  %s can go%s" (countOf removable "workspace") (if removable = 0 then "" else "; --apply removes them")
    Ok()

let private apply (repository: Repository) : Result<unit, string> =
    let removed, failed =
        tidy repository
        |> Seq.fold
            (fun (removed, failed) tidied ->
                match tidied.Outcome with
                | Outcome.Kept reason ->
                    printKept tidied.Workspace.Name reason
                    removed, failed
                | Outcome.Removed lost ->
                    printGoing "removed" tidied.Workspace.Name lost
                    removed + 1, failed
                | Outcome.Failed error ->
                    printfn "  FAILED    %s: %s" tidied.Workspace.Name error
                    removed, failed + 1)
            (0, 0)

    printfn "  %s removed" (countOf removed "workspace")

    if failed = 0 then
        Ok()
    else
        Error(countOf failed "removal" + " failed")

/// Run the command line `argv` in the directory `current`, giving the exit code.
let run (current: string) (argv: string list) : int =
    match parse current argv with
    | Ok Help ->
        printf "%s" helpText
        0
    | Error message ->
        eprintfn "%s\nRun jj-workspace-tidy --help for the options." message
        2
    | Ok(Tidy(mode, options, directories)) ->
        let results =
            directories
            |> List.map (fun directory ->
                printfn "%s" (Path.GetFullPath(directory, current))

                openRepository options (Path.GetFullPath(directory, current))
                |> Result.bind (
                    match mode with
                    | DryRun -> list
                    | Apply -> apply
                )
                |> Result.mapError (fun error -> printfn "  ERROR     %s" error))

        if results |> List.forall Result.isOk then 0 else 1

[<EntryPoint>]
let main argv =
    run Environment.CurrentDirectory (List.ofArray argv)
