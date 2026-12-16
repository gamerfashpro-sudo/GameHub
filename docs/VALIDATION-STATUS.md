# Validation status

This document distinguishes checks performed against the source tree from checks that require a Windows build environment. It must be updated with actual logs before a release is marked verified.

## Checks completed in the current source audit

- XML parsing passed for all XAML files, project files, application manifest, and shared build properties.
- All solution project paths and project-to-project references resolve.
- `MainWindow.xaml` contains 47 unique named controls; all 25 discovered XAML event handlers have matching methods in the code-behind.
- GitHub Actions workflow YAML parses successfully with the `on` key preserved as a string.
- Release scripts received structural checks only; they were not executed.
- Source archive ZIP CRC/integrity check passed.

## Checks not executed

- `dotnet restore`, Release compilation, xUnit tests, and Windows x64 publish.
- PowerShell execution of `Build-Release.ps1` and `Test-ReleaseArtifact.ps1`.
- Launch, installation, upgrade, backup/restore, platform integration, performance, and accessibility smoke tests on Windows 11.
- Code-signing and signature verification.

## Blocking environment requirements

The audit environment is Debian Linux and does not contain `dotnet`, `msbuild`, `csc`, `mono`, `pwsh`, or Windows SDK/WinUI 3 build components. Network name resolution for `dot.net` also failed during the attempted SDK bootstrap. WinUI 3 cannot be compiled or runtime-tested in this environment.

To complete the release gate, run the checked-in Windows CI workflow on a Windows runner (or run `scripts/Build-Release.ps1` on a Windows 10/11 x64 machine with Visual Studio 2022 WinUI workload, Windows SDK, and .NET 8 SDK). Then complete the clean-profile smoke-test checklist in `RELEASE.md`. For a public signed release, provide an organization-controlled code-signing certificate and verify the resulting signatures.

A source ZIP or static audit is not a verified application release.
