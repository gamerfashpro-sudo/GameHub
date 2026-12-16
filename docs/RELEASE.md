# Windows release procedure

## Build machine

Use a clean Windows 11 x64 machine or the `windows-2022` GitHub Actions runner. Install Visual Studio 2022 with the WinUI application development workload, Windows 10/11 SDK (10.0.19041 or newer), and .NET 8 SDK. Do not build WinUI 3 on Linux or macOS.

## Verify the solution

From the repository root in PowerShell:

```powershell
dotnet restore GameHub.sln
dotnet build GameHub.sln --configuration Release --no-restore
dotnet test tests/GameHub.Tests/GameHub.Tests.csproj --configuration Release --no-build
```

## Publish an unpackaged x64 build

```powershell
dotnet publish src/GameHub.App/GameHub.App.csproj `
  --configuration Release `
  --runtime win-x64 `
  --self-contained true `
  -p:WindowsPackageType=None `
  -p:WindowsAppSDKSelfContained=true `
  --output artifacts/GameHub-win-x64
```

Distribute the complete `artifacts/GameHub-win-x64` directory. Do not copy only the executable: the output includes the application dependencies and Windows App SDK runtime components required by this deployment mode. The first launch should be tested under a standard, non-administrator Windows account.

## Smoke-test checklist

- Launch GameHub and confirm the SQLite database and log directory are created under `%LocalAppData%\GameHub`.
- Switch System / Dark / Light themes, restart, and confirm the selection persists.
- Scan Steam, Epic, and accessible XboxGames locations; verify that unavailable stores report limitations rather than false success.
- Add a manual game, choose a cover, edit metadata, favorite it, and launch it.
- Verify playtime tracking with a game that starts a child process; test the five-minute idle threshold, controller-only foreground play, and a system sleep/resume cycle.
- Create and restore a database backup; verify the pre-restore safety copy exists.
- Export the library to CSV and open it in a spreadsheet application.
- Export a diagnostics ZIP, verify that it contains logs and runtime metadata but no database or cover assets, and review it for local paths before sharing.
- Create a collection, drag a game from the library panel to it, and remove a game from the collection.
- Open Steam News articles and verify links point to HTTPS sources.
- Test on a clean Windows profile with no pre-existing GameHub database.

## Signing and distribution

The current project is an unpackaged desktop application and does not include a signing certificate. Before public distribution, sign the executable and relevant binaries with an organization-controlled code-signing certificate, verify signatures, publish SHA-256 checksums, and retain the exact tested build artifact. Never commit a private signing key or certificate password to the repository or CI logs.

## Release gate

A release is not considered verified until the Windows workflow has completed restore, Release build, tests, and publish successfully, and the smoke-test checklist has been completed on a clean Windows 11 x64 environment. A static source check is not a substitute for these steps.

## Reproducible release package

On Windows PowerShell 7 or Windows PowerShell 5.1 with the .NET 8 SDK and Visual Studio/Windows SDK components installed, run:

```powershell
./scripts/Build-Release.ps1
```

The script performs restore, Release build, unit tests, self-contained `win-x64` publish, checks that `GameHub.App.exe` exists, creates `artifacts/GameHub-win-x64.zip`, and writes a matching SHA-256 file and a JSON build manifest containing the version, runtime, configuration, source commit (when available), and archive hash. `-SkipTests` is intended only for local packaging diagnostics; it must not be used for a verified release. `-OutputDirectory` can select another output folder.

The GitHub Actions workflow performs the same publish, packages the complete output directory, runs the same artifact audit, and uploads the ZIP, checksum, and build manifest. The workflow verifies required application binaries exist before packaging. Pushing a version tag such as `v0.1.0` additionally creates a GitHub Release with those files. The release workflow does not sign binaries; code signing remains a separate release gate.

## Versioning

The initial application version is `0.1.0`. Keep the app project version, application manifest version, and release tag aligned when preparing a new release. Use semantic versioning: increment the patch for fixes, minor for backward-compatible features, and major for incompatible changes.

## Validation status record

See [VALIDATION-STATUS.md](VALIDATION-STATUS.md) for the latest distinction between completed static checks and Windows-only release gates. Update it with actual CI logs and smoke-test results before declaring a verified release.
