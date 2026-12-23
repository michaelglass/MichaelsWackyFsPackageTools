/// Real jj repositories in temporary directories.
module JjWorkspaceTidy.Tests.JjFixtures

open System
open System.Diagnostics
open System.IO
open Tests.Common.TestHelpers

/// jj reads this file and nothing of the developer's own configuration: no signing, no
/// aliases, a fixed identity, and no tracking of a new file over 1 KiB. Set for the whole test process, because the tool under
/// test starts jj itself.
let private isolated =
    lazy
        (let config = Path.Combine(createTempDir (), "config.toml")

         File.WriteAllText(
             config,
             "[user]\nname = \"test\"\nemail = \"test@example.com\"\n[signing]\nbehavior = \"drop\"\n[snapshot]\nmax-new-file-size = \"1KiB\"\n"
         )

         Environment.SetEnvironmentVariable("JJ_CONFIG", config))

let private execute (program: string) (directory: string) (arguments: string list) : string =
    isolated.Force()
    let startInfo = ProcessStartInfo(program, arguments)
    startInfo.WorkingDirectory <- directory
    startInfo.RedirectStandardOutput <- true
    startInfo.RedirectStandardError <- true
    use started = Process.Start startInfo
    let stderr = started.StandardError.ReadToEndAsync()
    let stdout = started.StandardOutput.ReadToEnd()
    started.WaitForExit()

    if started.ExitCode <> 0 then
        failwithf "%s %A in %s: %s" program arguments directory stderr.Result

    stdout.Trim()

let jj (directory: string) (arguments: string list) : string = execute "jj" directory arguments

let write (directory: string) (relative: string) (content: string) : unit =
    let path = Path.Combine(directory, relative)
    Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
    File.WriteAllText(path, content)

/// A repository whose first commit ignores `ignored/`, with no remote.
let withUnpushedRepository (test: string -> unit) : unit =
    withTempDir (fun temporary ->
        let repository = Path.Combine(temporary, "repo")
        jj temporary [ "git"; "init"; "repo" ] |> ignore
        write repository ".gitignore" "ignored/\n"
        write repository "src/a.txt" "a\n"
        jj repository [ "commit"; "-m"; "first" ] |> ignore
        jj repository [ "bookmark"; "create"; "main"; "-r"; "@-" ] |> ignore
        test repository)

/// The same, with `main` pushed to a remote, so `trunk()` resolves to it.
let withRepository (test: string -> unit) : unit =
    withUnpushedRepository (fun repository ->
        execute "git" repository [ "init"; "-q"; "--bare"; "-b"; "main"; "../origin.git" ]
        |> ignore

        jj repository [ "git"; "remote"; "add"; "origin"; "../origin.git" ] |> ignore
        jj repository [ "git"; "push"; "--bookmark"; "main" ] |> ignore
        test repository)

/// Commit in the default workspace, and land it on the remote's main.
let landFromDefault (repository: string) (file: string) : unit =
    write repository file "landed\n"
    jj repository [ "commit"; "-m"; "land " + file ] |> ignore
    jj repository [ "bookmark"; "set"; "main"; "-r"; "@-" ] |> ignore
    jj repository [ "git"; "push"; "--bookmark"; "main" ] |> ignore

/// Add a workspace beside the repository, on trunk's commit, and give its directory.
let addWorkspace (repository: string) (name: string) : string =
    let directory = Path.Combine(Path.GetDirectoryName repository, name)

    jj repository [ "workspace"; "add"; "--name"; name; "-r"; "main"; directory ]
    |> ignore

    directory

let workspaceNames (repository: string) : string list =
    jj repository [ "workspace"; "list"; "--ignore-working-copy"; "-T"; "name ++ \"\\n\"" ]
    |> fun output -> output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
    |> List.ofArray
    |> List.map (fun name -> name.Trim().Trim '"')

/// Run `action` with the Unix permissions of `directory` set to `mode`, then give them back.
let withMode (directory: string) (mode: UnixFileMode) (action: unit -> unit) : unit =
    let before = File.GetUnixFileMode directory
    File.SetUnixFileMode(directory, mode)

    try
        action ()
    finally
        File.SetUnixFileMode(directory, before)
