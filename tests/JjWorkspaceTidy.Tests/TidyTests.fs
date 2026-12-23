module JjWorkspaceTidy.Tests.TidyTests

open System
open System.IO
open Swensen.Unquote
open Tests.Common
open JjWorkspaceTidy.Tidy
open JjWorkspaceTidy.Tests.JjFixtures

/// Options under which a workspace made a moment ago is long idle.
let private tomorrow: Options =
    {
        Untracked = KeepWorkspace
        IdleThreshold = TimeSpan.FromHours 1.0
        Now = DateTimeOffset.UtcNow.AddDays 1.0
    }

let private forced = { tomorrow with Untracked = DeleteThem }

let private opened options repository =
    match openRepository options repository with
    | Ok read -> read
    | Error error -> failwith error

let private verdictOf options repository name =
    survey (opened options repository)
    |> Seq.find (fun judged -> judged.Workspace.Name = name)
    |> _.Verdict

/// The outcome of a removal run for `name`, after checking that the listing just before
/// it promised the same, and that a kept workspace is still registered and on disk.
let private tidied options repository name =
    let promised = verdictOf options repository name

    let result =
        tidy (opened options repository)
        |> List.ofSeq
        |> List.find (fun tidied -> tidied.Workspace.Name = name)

    let isThere =
        List.contains name (workspaceNames repository), Directory.Exists result.Workspace.Root

    match result.Outcome with
    | Outcome.Kept reason ->
        test <@ promised = Verdict.Keep reason @>
        test <@ isThere = (true, true) @>
    | Outcome.Removed lost ->
        test <@ promised = Verdict.Remove lost @>
        test <@ isThere = (false, false) @>
    | Outcome.Failed _ -> ()

    result.Outcome

[<Fact>]
let ``a landed, idle workspace is removed, and the default workspace stays`` () =
    withRepository (fun repository ->
        addWorkspace repository "old" |> ignore
        test <@ tidied tomorrow repository "old" = Outcome.Removed [] @>
        test <@ tidied tomorrow repository "default" = Outcome.Kept KeepReason.DefaultWorkspace @>
        test <@ File.Exists(Path.Combine(repository, "src/a.txt")) @>)

[<Fact>]
let ``a workspace whose name needs quoting in a revset is removed`` () =
    withRepository (fun repository ->
        addWorkspace repository "two words" |> ignore
        test <@ tidied tomorrow repository "two words" = Outcome.Removed [] @>)

[<Fact>]
let ``a workspace on a commit that landed long ago is removed, though that commit has content`` () =
    withRepository (fun repository ->
        let old = addWorkspace repository "old"
        landFromDefault repository "b.txt"
        jj old [ "edit"; "main@origin"; "--ignore-immutable" ] |> ignore
        landFromDefault repository "c.txt"
        test <@ tidied tomorrow repository "old" = Outcome.Removed [] @>)

[<Fact>]
let ``a commit that is not in trunk keeps the workspace`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "new.txt" "new\n"
        jj work [ "commit"; "-m"; "not landed" ] |> ignore
        test <@ tidied tomorrow repository "work" = Outcome.Kept(KeepReason.Unlanded 1) @>)

[<Fact>]
let ``an edit jj had not seen yet keeps the workspace`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "src/a.txt" "edited\n"
        test <@ tidied tomorrow repository "work" = Outcome.Kept(KeepReason.Unlanded 1) @>
        test <@ File.ReadAllText(Path.Combine(work, "src/a.txt")) = "edited\n" @>)

[<Fact>]
let ``untracked files keep the workspace and are listed, until forced`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "ignored/secret.env" "x"
        write work "ignored/deep/log.txt" "x"
        let untracked = [ UntrackedEntry.Directory("ignored", 2) ]
        test <@ tidied tomorrow repository "work" = Outcome.Kept(KeepReason.UntrackedFiles untracked) @>
        test <@ tidied forced repository "work" = Outcome.Removed untracked @>)

[<Fact>]
let ``force does not let go of a commit that is not in trunk`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "new.txt" "new\n"
        test <@ tidied forced repository "work" = Outcome.Kept(KeepReason.Unlanded 1) @>)

[<Fact>]
let ``a file jj declines to track counts as untracked`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "src/large.txt" (String('x', 2048))
        let untracked = [ UntrackedEntry.File "src/large.txt" ]
        test <@ tidied tomorrow repository "work" = Outcome.Kept(KeepReason.UntrackedFiles untracked) @>)

[<Fact>]
let ``a repository cloned into a workspace counts as untracked`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "clone/.git/HEAD" "x"
        let untracked = [ UntrackedEntry.Directory("clone", 1) ]
        test <@ tidied tomorrow repository "work" = Outcome.Kept(KeepReason.UntrackedFiles untracked) @>)

[<Fact>]
let ``a recently active workspace is kept`` () =
    withRepository (fun repository ->
        addWorkspace repository "busy" |> ignore

        let options =
            { tomorrow with
                Now = DateTimeOffset.UtcNow.AddMinutes 5.0
            }

        test
            <@
                match tidied options repository "busy" with
                | Outcome.Kept(KeepReason.RecentlyActive(idle, threshold)) ->
                    idle < threshold && threshold = options.IdleThreshold
                | _ -> false
            @>)

[<Fact>]
let ``with no trunk bookmark every workspace is kept`` () =
    withUnpushedRepository (fun repository ->
        addWorkspace repository "old" |> ignore
        test <@ tidied forced repository "old" = Outcome.Kept KeepReason.NoTrunk @>)

[<Fact>]
let ``a trunk the default workspace does not descend from keeps every workspace`` () =
    withRepository (fun repository ->
        addWorkspace repository "old" |> ignore
        landFromDefault repository "b.txt"
        jj repository [ "new"; "main@origin-" ] |> ignore
        test <@ tidied tomorrow repository "old" = Outcome.Kept(KeepReason.TrunkAheadOfDefault 1) @>)

[<Fact>]
let ``a stale working copy is kept, and its files are left as they are`` () =
    withRepository (fun repository ->
        let stale = addWorkspace repository "stale"
        write stale "src/a.txt" "not snapshotted\n"
        write repository "b.txt" "b\n"
        jj repository [ "commit"; "-m"; "b" ] |> ignore
        jj repository [ "rebase"; "-r"; "stale@"; "-d"; "@-" ] |> ignore

        test
            <@
                match tidied forced repository "stale" with
                | Outcome.Kept(KeepReason.SnapshotFailed error) -> error.Contains "stale"
                | _ -> false
            @>

        test <@ File.ReadAllText(Path.Combine(stale, "src/a.txt")) = "not snapshotted\n" @>)

[<Fact>]
let ``a workspace whose directory is gone is kept on record`` () =
    withRepository (fun repository ->
        let gone = addWorkspace repository "gone"
        Tests.Common.TestHelpers.cleanupDir gone

        test
            <@
                match verdictOf tomorrow repository "gone" with
                | Verdict.Keep(KeepReason.DirectoryMissing _) -> true
                | _ -> false
            @>

        tidy (opened tomorrow repository) |> Seq.iter ignore
        test <@ List.contains "gone" (workspaceNames repository) @>)

[<Fact>]
let ``a directory that has become another repository's is kept`` () =
    withRepository (fun repository ->
        let reused = addWorkspace repository "reused"
        Tests.Common.TestHelpers.cleanupDir reused

        withRepository (fun other ->
            jj other [ "workspace"; "add"; "--name"; "reused"; "-r"; "main"; reused ]
            |> ignore

            test
                <@
                    match tidied tomorrow repository "reused" with
                    | Outcome.Kept(KeepReason.DirectoryIsNotIt _) -> true
                    | _ -> false
                @>))

[<Fact>]
let ``a workspace with another one inside it is kept, even forced`` () =
    withRepository (fun repository ->
        let outer = addWorkspace repository "outer"

        jj
            repository
            [
                "workspace"
                "add"
                "--name"
                "inner"
                "-r"
                "main"
                Path.Combine(outer, "inner")
            ]
        |> ignore

        test <@ verdictOf forced repository "outer" = Verdict.Keep(KeepReason.ContainsWorkspace "inner") @>)

[<Fact>]
let ``the workspace the tool is started in is kept`` () =
    withRepository (fun repository ->
        let here = addWorkspace repository "here"
        test <@ tidied tomorrow here "here" = Outcome.Kept KeepReason.StartedFromInside @>)

[<Fact>]
let ``the directory that holds the repository is kept under another name`` () =
    withRepository (fun repository ->
        let other = addWorkspace repository "other"
        jj repository [ "workspace"; "rename"; "renamed" ] |> ignore
        test <@ tidied forced other "renamed" = Outcome.Kept KeepReason.HoldsRepository @>)

[<Fact>]
let ``a link is listed, never followed, and its target survives a forced removal`` () =
    // Creating a link needs a privilege on Windows.
    if not (OperatingSystem.IsWindows()) then
        withRepository (fun repository ->
            let work = addWorkspace repository "work"
            let target = Path.Combine(Path.GetDirectoryName repository, "elsewhere")
            write target "kept.txt" "x"
            Directory.CreateDirectory(Path.Combine(work, "ignored")) |> ignore

            Directory.CreateSymbolicLink(Path.Combine(work, "ignored", "link"), target)
            |> ignore

            test <@ tidied forced repository "work" = Outcome.Removed [ UntrackedEntry.Directory("ignored", 1) ] @>
            test <@ File.Exists(Path.Combine(target, "kept.txt")) @>)

[<Fact>]
let ``a directory that cannot be read keeps the workspace, even forced`` () =
    // Windows has no such permissions.
    if not (OperatingSystem.IsWindows()) then
        withRepository (fun repository ->
            let work = addWorkspace repository "work"
            write work "ignored/a" "x"

            withMode (Path.Combine(work, "ignored")) UnixFileMode.None (fun () ->
                test
                    <@
                        match tidied forced repository "work" with
                        | Outcome.Kept(KeepReason.Unreadable _) -> true
                        | _ -> false
                    @>))
