# Git Line History

GitLab-style line-by-line blame and history for Visual Studio 2026 (and 2022 17.14+).

## Build

Requires the "Visual Studio extension development" workload.

```
dotnet test tests/GitLineHistory.Core.Tests
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" GitLineHistory.sln -restore -p:Configuration=Debug
```

A Debug build also deploys the extension into the experimental instance: run
`devenv.exe /rootsuffix Exp` to try it.
