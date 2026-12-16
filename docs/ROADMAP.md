# Roadmap

## Milestone 1 — Foundation
- [x] Solution and project boundaries
- [x] WinUI shell and navigation
- [x] SQLite persistence
- [x] Library query and CRUD foundation
- [x] Platform adapter contract
- [x] Initial Steam manifest discovery
- [x] Unit tests for core library behavior

## Milestone 2 — Library experience
- [x] Grid, detailed list, and compact views
- [x] Search across title, developer, publisher, genre, description, and platform
- [x] Combined platform/genre/installation/favorites filters and sorting, with preferences persisted locally
- [x] Local cover selection and artwork display in all library views
- [x] Manual metadata editing and local cover management
- [x] Remove-from-library action with confirmation, active-session protection, and no installation deletion
- [x] Dedicated game detail page with cover, metadata, installation details, playtime metrics, favorite, edit, and launch actions
- [x] Game detail editor, local cover management, and remove-from-library workflow

## Milestone 3 — Platform support
- [x] Steam scan hardening (registry detection, per-manifest error isolation, path validation)
- [ ] Real Windows validation
- [x] Epic manifest discovery with documented limitations
- [x] Xbox PC accessible-folder discovery (partial coverage; Microsoft Store package enumeration remains pending)
- [x] Safe local executable and Steam/Epic protocol launch handlers (Xbox capability reporting remains pending)

## Milestone 4 — Sessions and statistics
- [x] Process identity, child-process tracking, and idle-time exclusion while GameHub is running
- [x] Startup reconciliation for open sessions (unknown downtime is excluded rather than guessed)
- [x] Idle-time policy and automatic idle exclusion (five-minute inactivity threshold)
- [x] Manual playtime corrections recorded as explicit sessions
- [x] Duplicate process-session protection
- [x] Statistics dashboard based only on recorded sessions

## Milestone 5 — Product features
- [x] Collections UI for create, browse, add, remove, delete, and drag-and-drop from the library panel
- [x] Official Steam News API provider and source links (Epic/Xbox news providers remain pending)
- [x] Explainable in-library recommendations from genre, favorites, ratings, and playtime signals (external game discovery remains pending)
- [x] Theme engine with Dark / Light / System palette
- [x] Source-level theme-token contrast review and Light hint-token correction (runtime accessibility audit and advanced font scaling remain pending)

## Milestone 6 — Release quality
- [x] Windows CI workflow defined for Release build, tests, and self-contained x64 publish
- [ ] Windows CI execution, clean-machine smoke tests, and signed release validation
- [ ] Integration tests on clean Windows 11 VM
- [ ] Performance profiling with large libraries
- [x] SQLite backup/restore with integrity checks and pre-restore safety copy
- [x] Library metadata export to CSV
- [x] Windows packaging procedure and release smoke-test documentation
- [x] Repeatable PowerShell release script with ZIP and SHA-256 output
- [x] CI ZIP/checksum artifacts and version-tag GitHub Release publishing
- [x] Privacy-limited diagnostics bundle export
- [ ] Signed release validation

## Current iteration notes

Implemented in the library milestone:
- Search across game metadata and quick filters for all, installed, and favorite games, with dynamically populated genre and platform filters.
- Platform filtering and sorting by title, recent activity, playtime, date added, release date, platform, genre, and personal rating.
- Grid/list/compact presentation modes.
- Per-game local cover selection, persistent cover paths, and artwork display in all three library views.
- Collection summary for installed games, favorites, and recorded playtime.
- Game detail editor with metadata, personal rating, launch configuration, local covers, favorite toggling, and safe local/platform launch.
- Additional sorting tests for recent activity and playtime order.
- Platform scans refresh existing platform records without overwriting user-owned metadata, covers, ratings, or launch arguments.
- Steam manifest parsing rejects path traversal and skips unreadable files without aborting the rest of the scan.
- Steam News loads official news for up to 12 Steam games with bounded parallel requests and cached results.
- Manual playtime corrections are persisted as marked sessions and update aggregate playtime.
- Discover provides explainable suggestions from owned games; it avoids presenting external titles or unsupported preference claims.
- Settings now includes user-selected SQLite backup and restore workflows; restore validates the backup and creates an automatic copy of the current database first.
- Search text, quick filters, platform/genre filters, sort order, and library view persist locally across restarts.
- Duplicate process callbacks do not create multiple active trackers for the same process identity.

Still pending: online metadata/artwork providers, Epic/Xbox news providers, explainable external game recommendations, advanced accessibility controls and audit, broader Microsoft Store/Xbox package discovery, uninstall workflows, and Windows runtime validation.

## Current iteration — game detail experience and launch safety
- Added a dedicated in-app game detail page instead of opening the editor dialog immediately when a game is selected.
- The detail page shows local artwork, platform and installation state, recorded playtime, personal rating, last-played date, metadata, and launch paths.
- Added direct Play, Favorite, Edit details, and Back actions; returning to the previous section restores its content.
- Added a Windows command-line argument parser for quoted values, escaped quotes, backslashes, and explicit empty arguments. Arguments continue to be passed through `ProcessStartInfo.ArgumentList` with shell execution disabled.
- Limited imported custom cover images to 20 MB to avoid accidentally copying extremely large files into the app data directory.
- Added focused unit tests for command-line parsing edge cases.
- Debounced search input so rapid typing does not trigger a database refresh and preferences write for every keystroke.
- Reviewed main theme text tokens for contrast against the window surface and darkened the Light theme hint token; runtime accessibility checks remain pending.


## Release engineering iteration
- Added application version `0.1.0` and aligned the Windows application manifest version.
- Added `scripts/Build-Release.ps1` to run restore, Release build, unit tests, self-contained x64 publish, output validation, ZIP packaging, and SHA-256 generation on Windows.
- Tightened platform URI dispatch to accept only valid Steam app launch IDs and Epic app routes; added rejection and cancellation tests.
- Updated Windows CI to publish the ZIP and checksum as build artifacts and create a GitHub Release for `v*` tags.
- Actual Windows build, tests, signing, clean-profile install/launch, and smoke-test results remain required before calling a release verified.


## Diagnostics hardening iteration
- Diagnostics export now excludes reparse-point log files and ignores individual logs larger than 5 MiB.
- The archive includes at most 14 log files and copies no more than 20 MiB of log data in total, even if a log grows while being exported.
- Each export uses a unique temporary file, preventing concurrent exports to the same destination from deleting one another’s in-progress archive; cancellation cleans up only its own temporary file.
- Added regression tests confirming oversized logs are excluded, the report discloses export limits, cancellation preserves an existing archive, and concurrent exports do not interfere with each other.


## Release engineering follow-up

- [x] Add a release manifest with version, runtime, configuration, source revision, and archive checksum.
- [x] Verify required WinUI publish binaries before CI packaging.
- [x] Cache NuGet packages and cancel superseded CI runs.
- [ ] Execute the Windows workflow and review its build/test/publish artifacts.
- [ ] Complete clean-profile Windows 11 smoke tests and code-signing decision.


## Backup reliability follow-up

- [x] Validate backup before restore and retain a pre-restore safety copy.
- [x] Roll back automatically after any failure once the database file has been replaced, including sidecar cleanup, initialization, and cancellation.
- [x] Write backups to a validated temporary file before atomically replacing the destination.
- [x] Add regression tests for invalid restore input, active-database rejection, cancellation safety, and backup replacement.


## Release artifact verification follow-up

- [x] Verify required binaries in local and CI publish output.
- [x] Verify ZIP entry readability, checksum, and manifest consistency before release artifact upload.
- [ ] Execute the Windows pipeline and complete clean-machine runtime validation.
