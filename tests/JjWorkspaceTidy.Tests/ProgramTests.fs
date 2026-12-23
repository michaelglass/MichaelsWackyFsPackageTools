module JjWorkspaceTidy.Tests.ProgramTests

open System
open System.IO
open Swensen.Unquote
open Tests.Common
open Tests.Common.TestHelpers
open JjWorkspaceTidy.Program
open JjWorkspaceTidy.Tidy
open JjWorkspaceTidy.Tests.JjFixtures

/// What a run printed and its exit code.
let private ran (directory: string) (argv: string list) =
    withCapturedConsole (fun () -> run directory argv)

let private idle = [ "--idle-minutes"; "0" ]

[<Fact>]
let ``without --apply it lists and removes nothing; with it, the listed workspace goes`` () =
    withRepository (fun repository ->
        let old = addWorkspace repository "old"
        let listing, listed = ran repository idle

        test
            <@
                listed = 0
                && listing.Contains "  can go    old\n"
                && listing.Contains "1 workspace can go"
            @>

        test <@ Directory.Exists old @>

        let removal, removed = ran repository ("--apply" :: idle)
        test <@ removed = 0 && removal.Contains "  removed   old\n" @>
        test <@ removal.Contains "  keep      default: the default workspace\n" @>
        test <@ not (Directory.Exists old) @>)

[<Fact>]
let ``untracked files are named, and named again when forced away`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "ignored/a" "x"
        write work "ignored/b" "x"
        write work "large.txt" (String('x', 2048))
        let kept, _ = ran repository ("--apply" :: idle)
        test <@ kept.Contains "keep      work: 3 untracked files would be lost" @>
        test <@ kept.Contains " ignored/ (2 files)\n" && kept.Contains " large.txt\n" @>

        let forced, _ = ran repository ([ "--apply"; "--force" ] @ idle)
        test <@ forced.Contains "removed   work, with 3 untracked files\n" @>
        test <@ forced.Contains " ignored/ (2 files)\n" @>)

[<Fact>]
let ``each kept workspace has its own reason printed`` () =
    withRepository (fun repository ->
        let work = addWorkspace repository "work"
        write work "one.txt" "x"
        jj work [ "commit"; "-m"; "one" ] |> ignore
        write work "two.txt" "x"
        addWorkspace repository "busy" |> ignore
        let output, code = ran repository [ "--apply" ]
        test <@ code = 0 && output.Contains "  0 workspaces removed\n" @>
        test <@ output.Contains "  keep      work: 2 commits not in trunk()\n" @>
        test <@ output.Contains "  keep      busy: active 0 min ago, less than 1.0 h\n" @>)

[<Fact>]
let ``a directory that cannot be deleted whole is reported, and fails the run`` () =
    // Windows has no such permissions.
    if not (OperatingSystem.IsWindows()) then
        withRepository (fun repository ->
            let work = addWorkspace repository "work"
            write work "ignored/a" "x"

            withMode (Path.Combine(work, "ignored")) (UnixFileMode.UserRead ||| UnixFileMode.UserExecute) (fun () ->
                let output, code = ran repository ([ "--apply"; "--force" ] @ idle)
                test <@ code = 1 && output.Contains "  ERROR     1 removal failed\n" @>
                test <@ output.Contains "  FAILED    work: jj has forgotten it, but " @>))

[<Fact>]
let ``each repository given is read, and one that cannot be read fails the run`` () =
    withRepository (fun repository ->
        addWorkspace repository "old" |> ignore

        withTempDir (fun nowhere ->
            let output, code = ran nowhere ([ "."; repository ] @ idle)
            test <@ code = 1 @>
            test <@ output.Contains "  ERROR     " && output.Contains "  can go    old\n" @>))

[<Fact>]
let ``a directory that does not exist fails the run`` () =
    withTempDir (fun nowhere ->
        let output, code = ran nowhere [ "missing" ]
        test <@ code = 1 && output.Contains "could not start jj" @>)

[<Fact>]
let ``by default nothing is removed, an hour of idleness is asked for, and files are kept`` () =
    test
        <@
            match parse "/here" [] with
            | Ok(Tidy(DryRun, options, [ "/here" ])) ->
                options.IdleThreshold = TimeSpan.FromHours 1.0
                && options.Untracked = KeepWorkspace
            | _ -> false
        @>

[<Theory>]
[<Xunit.InlineData("--aply")>]
[<Xunit.InlineData("--idle-minutes")>]
[<Xunit.InlineData("--idle-minutes soon")>]
[<Xunit.InlineData("--idle-minutes -5")>]
let ``arguments that make no sense are refused, and nothing is read`` (argv: string) =
    let output, code = ran "/nowhere" (List.ofArray (argv.Split ' '))
    test <@ code = 2 && output = "" @>

[<Fact>]
let ``--help prints the usage`` () =
    let output, code = ran "/nowhere" [ "--help" ]
    test <@ code = 0 && output.StartsWith "Usage: jj-workspace-tidy" @>
