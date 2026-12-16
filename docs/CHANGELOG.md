# Changelog

## Unreleased
- Hardened diagnostics export with bounded log sizes, reparse-point exclusion, unique temporary files, and safe cleanup during cancellation or concurrent exports.

## Current development iteration

- Added a safe remove-from-library action. It refuses to remove a game with an active tracked session, confirms that recorded history and collection memberships will be removed, and never deletes the installation files.

- Added collection drag-and-drop: select a collection, then drag games from the adjacent library panel onto the collection strip. Duplicate membership remains idempotent.
- Added persisted Dark, Light, and System appearance modes. The WinUI root applies the selected theme and the application palette switches through ThemeDictionaries/ThemeResource rather than retaining fixed dark-mode colors.
- Added CSV export for library metadata, installation state, ratings, playtime, timestamps, and local paths. Output is UTF-8 with BOM, RFC-style quoted fields, formula-injection mitigation for text cells, and atomic replacement.
- Added Windows process-tree monitoring for locally launched games. Descendants are discovered through Toolhelp snapshots and retained by PID plus process start-time identity, so a launcher can exit while the actual game remains active.
- Added system-idle exclusion: samples after five minutes without keyboard/mouse input are excluded while the game is not foreground; a foreground game remains countable for controller-only play. Five-second sampling gaps are capped to avoid crediting sleep or long scheduling stalls.
- Added a deterministic playtime counter and domain-level tracked-duration completion, with tests for idle samples, oversized sampling gaps, and invalid duration boundaries.
- Added a privacy-limited diagnostics ZIP export with recent logs and runtime metadata; the database and library assets are excluded.
- Extended Windows CI to publish a self-contained unpackaged win-x64 artifact after Release build and unit tests.
- Added a Windows release procedure and clean-machine smoke-test checklist.
- Reconciled the archive's duplicated project trees and retained the more complete source tree as the single canonical solution.
- Added safe platform-scan refresh behavior that updates discovered installation facts without overwriting user-owned metadata, covers, ratings, or launch arguments.
- Hardened Steam manifest scanning against unreadable files and path traversal in `installdir` values.
- Added duplicate-process protection and a race-safe monitor registration path for playtime sessions.
- Added manual playtime entries, persisted as completed sessions marked as manual corrections.
- Added explainable Discover suggestions based only on the user's existing library and explicit preference signals.
- Added SQLite backup and restore, including integrity checks, staged replacement, automatic pre-restore safety copies, and additive schema upgrades.
- Added atomic JSON persistence for search, filters, sort order, and library presentation preferences.
- Added a Windows GitHub Actions workflow for restore, build, and unit tests.
- Expanded tests for recommendation ranking, discovery refresh, manual sessions, and database backup/restore.

## Validation status

Static XML/XAML parsing, XAML event-handler checks, project-reference checks, source delimiter checks, and workflow YAML parsing pass in the available environment. A .NET SDK and Windows App SDK are not installed in the current Linux environment, so C# compilation, unit-test execution, WinUI launch, and Windows integration checks remain pending on a Windows runner.


## Unreleased — detail page and launch hardening
- Added a dedicated game detail page with artwork, library metrics, metadata, installation paths, and direct game actions.
- Added return navigation to the originating library section after viewing a game.
- Added Windows-style argument parsing and tests for quoted paths, escaped quotes, trailing backslashes, and empty arguments.
- Limited imported cover image size to 20 MB.
- Debounced library search refreshes and preference writes to reduce repeated work while typing.
- Reviewed theme text contrast tokens and improved Light theme hint text contrast; documented remaining Windows accessibility checks.

## [Unreleased]

### Added
- Repeatable Windows release packaging script, SHA-256 checksum generation, and CI tag-release publishing.
- Initial application version metadata (`0.1.0`).
- Launcher tests for missing executables, invalid protocol schemes, malformed Steam/Epic routes, and cancellation.

### Security
- Restricted protocol dispatch to structurally valid Steam `run/<appId>` and Epic `apps/<appName>` launch routes.


### Release pipeline hardening

- Added NuGet package caching and per-ref workflow concurrency to reduce redundant CI work.
- Added publish-payload checks before packaging the Windows x64 artifact.
- Added a machine-readable release manifest with source revision and archive SHA-256.
- Local release packaging now emits the same manifest alongside the ZIP and checksum.


## Backup and restore reliability

- Backup creation now writes and validates a unique temporary SQLite file before replacing the selected destination, preserving an existing backup if creation fails.
- Restore now rolls back to its safety copy after any failure that occurs after the database swap, including sidecar cleanup, schema initialization, and cancellation.
- Added regression coverage for invalid restore files, active-database rejection, cancellation safety, active-database preservation, and replacement of an existing backup.


## Release artifact verification

- Added a reusable PowerShell audit for the final Windows ZIP, SHA-256 file, and JSON manifest.
- The audit checks required application binaries and reads every compressed ZIP entry to detect archive corruption.
- Wired the audit into both the local release script and Windows CI before artifacts are uploaded.
