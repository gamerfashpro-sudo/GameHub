# GameHub

Native Windows 11 game library and launcher. This repository starts with a modular foundation built around C#, WinUI 3, MVVM, SQLite, and platform adapters.

## Requirements

- Windows 10 version 19041 or newer (Windows 11 recommended)
- Visual Studio 2022 17.12+ with **.NET desktop development**, **WinUI application development**, and Windows 10/11 SDK workloads
- .NET 8 SDK
- Windows App SDK 1.6 (the release pipeline publishes a self-contained Windows App SDK deployment)

## Build

For a complete local release package on Windows, run `./scripts/Build-Release.ps1`. It restores, builds, tests, publishes, packages the x64 output, and generates a SHA-256 checksum. See [docs/RELEASE.md](docs/RELEASE.md) for the release gate and signing requirements.


Open `GameHub.sln` in Visual Studio and restore NuGet packages, then set `GameHub.App` as startup project.

```powershell
dotnet restore GameHub.sln
dotnet build GameHub.sln -c Debug
dotnet test GameHub.sln -c Debug
```

WinUI 3 requires Windows. The source bundle was authored in a non-Windows environment, so a Windows build and runtime validation are still required.

## Current implementation

- WinUI 3 desktop shell with navigation and a library-first landing page
- MVVM and dependency injection
- SQLite persistence through EF Core
- Game, platform, collection, and play-session domain models
- Library query service with search, platform/favorite/installation filters, configurable sorting, and debounced search updates
- Grid, list, and compact library layouts with search, filters, sorting, and collection summary
- Dedicated game detail page with cover artwork, platform and installation state, playtime/rating/last-played metrics, metadata, installation paths, and direct Play/Favorite/Edit actions
- Game detail editor with title, developer, publisher, genre, description, personal 0–10 rating and rating-based sorting, launch configuration, favorite management, collection actions, and local launch
- Custom cover images can be selected or removed; artwork is displayed in grid, list, compact, and detail layouts, with a 20 MB import size limit
- Process-tree playtime tracking for games launched by GameHub, with persisted sessions, duplicate-process protection, startup reconciliation, child-process observation, and five-minute idle exclusion while GameHub is running
- Manual playtime corrections saved as completed, explicitly marked session records
- Collection management: create, view, delete, add games, and remove games without touching installations; drag games from the library panel onto the selected collection
- Statistics dashboard based on recorded playtime, favorites, installation state, and platform distribution
- Explainable in-library recommendations based on favorite genres, high personal ratings, and established playtime preferences
- Persisted library preferences for search, filters, sorting, and grid/list/compact view
- Dark, Light, and System appearance modes with a theme-aware application palette
- SQLite backup and restore with integrity/schema checks and an automatic safety backup before replacement
- CSV library export with spreadsheet-formula injection mitigation and atomic output replacement
- User-initiated diagnostics ZIP export with recent logs and runtime metadata; database and game library are excluded
- Safe remove-from-library workflow with confirmation; installations and files are never deleted by this action
- Manual game creation model and process launch service
- Steam installation discovery from standard folders and Windows registry, plus multi-library manifest scanning with per-file error isolation and path-traversal protection
- Epic local manifest discovery and partial XboxGames/MicrosoftGame.config discovery
- Steam and Epic URI launch fallback when a local executable is unavailable; protocol dispatch validates the expected Steam/Epic route shape
- Repeat platform scans refresh discovered title, installation state, and executable path without erasing user-managed metadata or artwork
- Official Steam News provider with bounded concurrency, short-lived caching, sanitized summaries, and validated HTTP(S) source links
- Unit tests for library filtering, deduplication, sorting, collection uniqueness/membership, Steam news parsing and URL validation, Windows argument parsing, domain invariants, idle-adjusted playtime samples, interrupted sessions, manual corrections, discovery refresh, recommendation explanations, CSV export, diagnostics export, preferences, and backup/restore
- Windows GitHub Actions workflow for Release build, unit tests, self-contained unpackaged win-x64 publish, ZIP packaging, SHA-256 checksum, and tag-triggered GitHub Releases

## Deliberate limitations

- Steam discovery reads local Steam configuration and `appmanifest_*.acf` files. It does not authenticate, access private account data, or bypass Steam.
- Epic discovery reads local `.item` manifests and does not authenticate or access private account data. Xbox discovery currently scans accessible `XboxGames` folders and `MicrosoftGame.config`; it does not enumerate every Microsoft Store/Xbox package or protected WindowsApps installation.
- Playtime tracking follows the launched process and descendants observed in Windows process snapshots while GameHub is running. It excludes periods with no keyboard/mouse input for more than five minutes while the tracked game is not the foreground app. A foreground game remains countable to support controller-only play; consequently, time spent idle in a foreground pause menu may still count. Sampling is performed every five seconds, so very short activity transitions are approximate. Windows sleep time is not credited because long sampling gaps are capped. Descendant processes that start and exit entirely between snapshots may be missed. If GameHub is closed while a game is running, startup can only verify the original process identity; unknown downtime and the pre-shutdown child-process tree are not reconstructed. Steam/Epic URI launches cannot expose the actual game process and are not tracked.
- News is currently provided for Steam games in the library. Epic/Xbox news and online metadata/artwork providers are not implemented. External game catalog recommendations and advanced accessibility controls remain pending; the core Dark/Light/System palette is implemented.
- Uninstall is intentionally not implemented in this foundation.

## Data

The database and cached assets are stored under `%LocalAppData%\\GameHub`. The application does not require administrator privileges.

## Architecture

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/ROADMAP.md](docs/ROADMAP.md), [docs/ACCESSIBILITY.md](docs/ACCESSIBILITY.md), and [docs/RELEASE.md](docs/RELEASE.md) for architecture, remaining work, accessibility status, and the Windows release procedure.


### Backup safety

Database backups are created into a unique temporary SQLite file, integrity-checked, and only then moved over the destination. Restore validates the selected database and creates a safety backup first; if initialization fails or is cancelled after replacement, GameHub attempts to restore the previous database automatically.
