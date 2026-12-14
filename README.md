# Git Line History

GitLens-style blame, history, commit graph and repository views inside Visual Studio 2026 (also installs in Visual Studio 2022 17.14+), with links to GitLab.

## Install

1. Download the latest `GitLineHistory-<version>.vsix` from [Releases](https://github.com/sezerakr/GitLineHistory/releases/latest).
2. Close Visual Studio, double-click the `.vsix` and click **Install**.
3. Open a file in a git repository: blame appears at the end of the caret line. More windows are under **View → Git Line History**.

Requirements: Visual Studio 2026, or 2022 version 17.14 or later (x64 or Arm64), and [Git for Windows](https://git-scm.com/download/win) on `PATH` (or set its path in the options).

## Features

| Feature | How to use it |
|---|---|
| Inline blame | Dimmed `Author, 3 days ago • Subject` at the end of the caret line. |
| Blame margin | Off by default (turn on with **Toggle Blame Margin**). Column beside the line numbers: one label per block of lines from the same commit, with an age colour bar (newer = brighter). Click a block to open its commit. |
| Hover card | Hover the margin or the inline text: full message, author and email, date, SHA with **Copy SHA**, and links. |
| Blame before this change | Opens the file as it was before the commit, read-only and blamed, so you can keep stepping back. |
| Open in GitLab | Opens the line in the commit that last changed it on GitLab (gitlab.com or self-hosted). |

### Windows (View → Git Line History)

| Window | What it does |
|---|---|
| Inspect | Commit details for the line under the caret, updating as you move (**Pin** to keep one). Uncommitted lines show the working-tree changes. Double-click a file for its diff. |
| File History | GitLens-style list of every commit that touched the active file, following renames: author avatar, message, "author, 3 days ago" and SHA, plus an "Uncommitted changes" row when the file is modified. Expand a commit to see the files it changed. Follows the editor (or pin it); filter box; right-click for diff, file at revision, blame before, compare. |
| Line History | Only the commits that changed the caret line or selected lines (works with unsaved edits). Follows the caret. |
| Visual File History | Bubble timeline of the active file: one lane per author, bubble size = lines changed, additions/deletions bars, range buttons (All, 1 year … 1 month). Click = Inspect, double-click = diff. |
| Commit Graph | All branches (or just HEAD) with lanes, branch/tag badges, an "Uncommitted changes" row, find box (Enter / Shift+Enter), loads more as you scroll and refreshes when branches change. |
| Search & Compare | Search commits by message, author, SHA, file path or changed text (plain or regex). Compare any two branches, tags or commits, or a ref with the working tree: changed files with diffs and the commits on each side. |
| Repositories | Current branch with ahead/behind, local and remote branches, tags, stashes (expand for files and diffs), contributors, worktrees and remote names. Right-click for graph, compare and GitLab links. |

The extension only reads your repository: checkout, merge, stash apply and the like stay with Visual Studio's own Git tools.

Editor right-click menu → **Git Line History**:

- Toggle Inline Blame
- Toggle Blame Margin
- Copy Commit SHA for Line
- Show Commit Details for Line
- Show File History
- Show Line History
- Show Visual File History
- Show Line's Commit in Commit Graph
- Open Line in GitLab
- and every window listed above

Solution Explorer → right-click a file → **Git Line History**:

- File History
- Visual File History

All of them can be bound to keys under Tools → Options → Environment → Keyboard (search for `GitLineHistory`).

## Settings

Tools → Options → Git Line History → General.

| Setting | Default |
|---|---|
| Show inline blame | on |
| Show blame margin | off |
| Date format | Relative |
| Show age colour bar | on |
| Maximum file size (bytes) | 1048576 |
| Remote name | `origin` |
| GitLab web base URL | empty (derived from the remote) |
| git.exe path | empty (git from PATH) |

Set **GitLab web base URL** when your GitLab's web address differs from its git address, for example a different SSH host name, an install under a sub-path like `https://host/gitlab`, or a non-standard web port.

## Privacy

No data leaves your machine. Author names and emails come from your local repository and are only shown inside Visual Studio. The extension makes no network calls. **Open in GitLab** just opens a link in your browser. Remote URLs are never displayed, since they can contain access tokens.

## Build

Requires the "Visual Studio extension development" workload.

```
dotnet test tests/GitLineHistory.Core.Tests
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" GitLineHistory.sln -restore -p:Configuration=Release
```

The package is written to `src/GitLineHistory.Vsix/bin/Release/net48/GitLineHistory.Vsix.vsix`. Double-click it to install.

A Debug build also deploys the extension into the experimental instance: run `devenv.exe /rootsuffix Exp` to try it without installing.

## License

[MIT](LICENSE)
