# Git Line History

A Visual Studio extension (VSIX) that brings GitLens-style git views into Visual Studio 2026 (and VS 2022 17.14+): inline blame, a blame margin, hover cards, Inspect, File/Line History, Visual File History, Commit Graph, Search & Compare and a Repositories view, plus "Open in GitLab" links. User-facing docs are in `README.md`.

## Layout

| Path | What it is |
|---|---|
| `src/GitLineHistory.Core` | `netstandard2.0` engine with no Visual Studio dependency. It runs the `git` CLI and parses its output: blame, history, line mapping, graph data and lane layout, refs, search, compare, working-tree status, visual-history layout, GitLab URLs. |
| `src/GitLineHistory.Vsix` | `net48` VSIX: MEF editor parts (`Editor/`: inline blame, margin), commands (`Commands/`, wired in `VSCommandTable.vsct` and `PackageIds.cs`), tool windows (`UI/`), services (`Services/`) and options (`Options/`). Uses Community.VisualStudio.Toolkit. |
| `tests/GitLineHistory.Core.Tests` | xUnit tests for Core, run on `net9.0` and `net48`. `TestRepo` builds real temporary git repositories. |

## Build and test

```
dotnet test tests/GitLineHistory.Core.Tests
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" GitLineHistory.sln -restore -p:Configuration=Release
```

- Building needs the "Visual Studio extension development" workload. Use MSBuild for the VSIX; `dotnet build` can't build it.
- Output: `src/GitLineHistory.Vsix/bin/Release/net48/GitLineHistory.Vsix.vsix`.
- A Debug build deploys to the experimental instance: `devenv.exe /rootsuffix Exp`.
- The VS analyzer warnings (VSTHRD*, VSSDK007) in the build are known and don't fail it.

## Rules

- **Read-only.** Never run git commands that change a repository (checkout, commit, merge, stash apply, push, …). Visual Studio's own Git tools do those.
- **No network and no telemetry.** Nothing leaves the machine; "Open in GitLab" only opens a browser URL. Never display remote URLs, because they can contain tokens.
- **Never block the UI thread.** All git work runs on background threads with cancellation. Hidden windows do no git work.
- **No option injection.** User-supplied refs go through `RefGuard`, which rejects names starting with `-`.
- **Git timeouts:** 15 s by default, 60 s for heavy commands (graph pages, search, compare).
- **New logic goes in Core, with tests first.** Write the tests against real temp repos (`TestRepo`), not mocks of git output.
- **UI is built in code** (WPF, no XAML views) and themed only with VS theme keys (`EnvironmentColors`, `TreeViewColors`, `SearchControlColors`, …) so every VS theme works. Shared helpers are in `UI/Ui.cs`. Shared styles and the row templates for the commit list are in `UI/Theme.xaml`, a resource dictionary. Toolbars use VS icons (`KnownMonikers`) for actions such as Follow, Pin and Refresh.
- **Commits** use Conventional Commits with a `core` or `vsix` scope, e.g. `feat(core): …` or `fix(vsix): …`.

## Releasing

1. Bump the version in both `src/GitLineHistory.Vsix/source.extension.vsixmanifest` (`Identity Version`) and `PackageIds.cs` (`Vsix.Version`).
2. Run the tests, then make the Release build.
3. Tag `vX.Y.Z` and push the tag.
4. Create the GitHub release with `gh release create`, attaching the `.vsix` renamed to `GitLineHistory-X.Y.Z.vsix`.

License: MIT (`LICENSE`, also packed into the VSIX).
