# Git Line History

GitLab-style line-by-line blame and history inside Visual Studio 2026 (also installs in Visual Studio 2022 17.14+).

## Features

| Feature | How to use it |
|---|---|
| Inline blame | Dimmed `Author, 3 days ago • Subject` at the end of the caret line. |
| Blame margin | Off by default (turn on with **Toggle Blame Margin**). Column beside the line numbers: one label per block of lines from the same commit, with an age colour bar (newer = brighter). Click a block to open its commit. |
| Hover card | Hover the margin or the inline text: full message, author and email, date, SHA with **Copy SHA**, and links. |
| Commit details | Window with the commit header, message and changed files; double-click a file for Visual Studio's diff. |
| File history | All commits that touched the file, following renames. |
| Line history | Only the commits that changed the selected lines (works with unsaved edits). |
| Blame before this change | Opens the file as it was before the commit, read-only and blamed, so you can keep stepping back. |
| Open in GitLab | Opens the line in the commit that last changed it on GitLab (gitlab.com or self-hosted). |

Editor right-click menu → **Git Line History**:

- Toggle Inline Blame
- Toggle Blame Margin
- Copy Commit SHA for Line
- Show Commit Details for Line
- Show File History
- Show Line History
- Open Line in GitLab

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

No data leaves your machine. Author names and emails come from your local repository and are only shown inside Visual Studio. The extension makes no network calls. **Open in GitLab** just opens a link in your browser.

## Build

Requires the "Visual Studio extension development" workload.

```
dotnet test tests/GitLineHistory.Core.Tests
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" GitLineHistory.sln -restore -p:Configuration=Release
```

The package is written to `src/GitLineHistory.Vsix/bin/Release/net48/GitLineHistory.Vsix.vsix`. Double-click it to install.

A Debug build also deploys the extension into the experimental instance: run `devenv.exe /rootsuffix Exp` to try it without installing.
