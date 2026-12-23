# JjWorkspaceTidy

Lists the stale [jj](https://jj-vcs.github.io/jj/) (Jujutsu) workspaces of a repository, and removes them when you ask it to, without losing work.

> **Status: early alpha, and substantially AI-written.** Behavior and flags shift between versions and rough edges are expected — your mileage may vary. Issues and PRs welcome.

## Why

`jj workspace add` makes it cheap to start work in a new directory, and nothing cleans up afterwards. Doing it by hand has two traps. `jj abandon` on a finished workspace's commit can rewrite history that is already published, because a merged workspace sits on an ancestor of trunk. And deleting the directory loses every file that is in no commit, ignored files among them.

## Installation

```bash
dotnet tool install -g JjWorkspaceTidy
```

It runs the `jj` on your PATH, and is tested with jj 0.47.

## Usage

```bash
# The repository you are in: what can go, and why the rest stays
jj-workspace-tidy

# Remove what can go
jj-workspace-tidy --apply

# Several repositories
jj-workspace-tidy ~/code/one ~/code/two
```

Output:

```
/home/me/code/one
  keep      default: the default workspace
  can go    fix-typo
  keep      new-parser: 3 commits not in trunk()
  keep      try-cache: 41 untracked files would be lost; --force deletes them
              .env.local
              bin/ (40 files)
  1 workspace can go; --apply removes them
```

| Option | Meaning |
|--------|---------|
| `--apply` | Remove the workspaces that can go. Without it, nothing is removed. |
| `--force` | Let a workspace go although it has untracked files, which are then deleted with it. It changes no other rule. |
| `--idle-minutes <n>` | How long ago a workspace's commit must have been written. The default is 60. |

The exit code is 0 when every repository was read and every removal worked, 1 when one did not, and 2 for arguments that make no sense.

## When a workspace can go

The tool first runs `jj status` inside the workspace, so that jj records what is on disk in `@`. (This is the only thing a run without `--apply` changes.) The workspace can go when all of these then hold:

- **Everything it has is in trunk:** the revset `::@ ~ ::trunk() ~ empty()` is empty. An edit you never committed is part of `@` by now, so it keeps the workspace.
- **It is idle:** its commit was written at least `--idle-minutes` ago.
- **It has no untracked files.** These are the files on disk that `@` does not hold: ignored files, and files jj declined to track. No commit has them, so deleting the directory would lose them. Build output counts too. Look at the list, then use `--force` if none of it matters.

It is always kept when:

- it is the default workspace, the directory holding the repository, or the workspace you are in;
- jj cannot record what is on disk, as with a stale working copy. The tool never runs `jj workspace update-stale`, which can itself lose edits;
- `trunk()` is the root commit, because the repository has no trunk bookmark on a remote. Set `revset-aliases."trunk()"` if yours has another name;
- `trunk()` is not an ancestor of the default workspace's commit;
- its directory is missing, belongs to something else by now, or contains another workspace.

With `--apply`, each workspace is judged right before it is removed, by the same code that makes the list.

## What removal does

`jj workspace forget`, then the directory is deleted. No commit is abandoned.

## License

[MPL-2.0](https://mozilla.org/MPL/2.0/)
