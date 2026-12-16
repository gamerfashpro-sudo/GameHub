# Architecture

## Stack decision

GameHub uses C# + WinUI 3 because the target is Windows 11 and the product needs native windowing, filesystem access, process monitoring, URI activation, and low-overhead desktop UI. WPF remains mature but does not provide the same modern Windows App SDK surface. Tauri and Electron add a web runtime and a second application boundary without a compelling advantage for this Windows-only product.

The first implementation targets .NET 8 and Windows App SDK 1.6 for a conservative, well-supported WinUI baseline. The framework target can be upgraded after validating the chosen Windows App SDK and packaging toolchain on the actual Windows build machine.

## Projects

- `GameHub.Core`: domain entities, contracts, and application services, including library queries, collection workflows, and explainable in-library recommendations. No UI dependencies.
- `GameHub.Infrastructure`: SQLite, Steam/Epic/Xbox discovery, process and URI launching, process-based play-session monitoring, and the Steam News provider.
- `GameHub.App`: WinUI 3 views, view models, navigation, and composition root.
- `GameHub.Tests`: unit tests for deterministic business logic.

## Boundaries

The UI calls application services, not platform-specific APIs. Each platform implements `IPlatformIntegration`. Integrations return normalized `DiscoveredGame` values; the library service handles deduplication and persistence. Missing external metadata is represented as null rather than fabricated.

## Data ownership

SQLite is the source of truth for user-owned library state, collections, favorites, and sessions. Collection membership is a separate join entity; deleting a collection never deletes its games. Platform scans are discovery inputs, not authority to delete user records. Cover artwork selected by the user is copied into the GameHub local data directory so the library does not depend on the original file location. Steam news is retrieved through the public `ISteamNews/GetNewsForApp` endpoint, cached briefly, and limited to validated HTTP(S) source links. Removing a game from GameHub never deletes its installation. Play sessions store the process identifier and process start time so a restarted app can distinguish the original process from a reused PID. When the original process cannot be verified after downtime, the session is marked interrupted and unknown time is not added.

## Security

Game launching uses `ProcessStartInfo.ArgumentList`, never shell-concatenated command strings. No elevation is requested. Platform discovery is read-only. Filesystem scans are limited to known platform manifest locations and accessible XboxGames roots; protected WindowsApps package folders are not traversed. Playtime monitoring observes only the process GameHub launched; it does not inject into games or inspect game memory.


## Discovery synchronization and session integrity

Platform discovery is an upsert by `(PlatformId, PlatformGameId)`: subsequent scans refresh platform-owned facts such as title, installation state, install directory, and discovered executable. User-owned fields such as custom artwork, description, developer, publisher, genre, rating, and launch arguments are retained. Steam manifest reads are isolated per file, and `installdir` is constrained to a child of `steamapps/common`.

Steam and Epic protocol launches are supported when no direct executable is available. Protocol dispatch does not expose a trustworthy game process and therefore does not create a process-tracked playtime session. Manual playtime corrections are stored as completed sessions with `IsManualCorrection` set. Duplicate tracking callbacks for the same process identity are ignored.

The startup initializer applies additive SQLite schema upgrades because `EnsureCreated` does not evolve an existing database. New columns are added only after inspecting the current table schema, making these upgrades safe to repeat.


## Recommendation boundaries

Discover ranks only games already in the local library. Preference signals are explicit and inspectable: favorite genres, personal ratings of at least 8/10, and at least two hours of recorded playtime. Candidates are not presented as preference matches unless they share a genre with those signals; when there is no signal, the page falls back to clearly labeled unplayed library entries. External game catalog recommendations are not implied.


## Database backup and restore

Backups use SQLite's online backup API to create a consistent snapshot rather than copying a potentially active database file. Restore validates SQLite integrity and the required GameHub tables, creates a timestamped safety backup of the current database, stages and validates the selected file, then replaces the database and reapplies additive schema upgrades. The operation is serialized within the backup service; all normal repository contexts remain short-lived.


## Local preferences

Library presentation and query preferences are stored separately from the SQLite game catalog in a small versioned JSON file under the local GameHub data directory. Writes use a temporary file followed by replacement so an interrupted save does not leave a partially written preferences file. Invalid or unsupported values fall back to safe defaults.


## Process-tree playtime tracking and idle policy

When GameHub launches a local executable, the tracker stores the root process ID and UTC start time. On Windows it samples the documented Toolhelp process snapshot API every five seconds and remembers child identities (PID plus process start time) while their tracked parent is still alive. Remembered descendants continue to be monitored if the original launcher exits first. PID reuse is rejected by comparing process start times.

The tracker samples the Windows last-input timestamp and excludes a sample when the user has been idle for at least five minutes and the tracked process tree is not the foreground app. A foreground game remains countable to support controller-only play; time spent idle in a foreground pause menu may therefore still count. It caps elapsed time between samples to twice the polling interval so sleep, suspend, or scheduling stalls are not blindly credited. This is an estimate, not anti-cheat-grade telemetry: short-lived children between snapshots may be missed, and activity is system-wide rather than game-window-specific. If GameHub is closed, only the original process identity can be reconciled on the next launch; unknown downtime and descendants are deliberately not inferred.


## Theme and library export

The application palette is centralized in WinUI theme dictionaries. The root view selects `ElementTheme.Default`, `Dark`, or `Light`, and XAML uses `ThemeResource` keys so backgrounds, text, borders, and accent colors change together. The selected mode is persisted with the other local preferences.

Library CSV export is read-only and includes user-managed metadata, platform identity, installation state, ratings, playtime, and local paths. Every field is quoted, text beginning with spreadsheet formula characters (including after leading whitespace) is prefixed with an apostrophe, and the completed temporary file replaces the destination only after a successful flush.

Collections include a drag source panel for the local library. A user selects a target collection and drops a game onto the collection strip; membership insertion is idempotent and does not modify the game installation.


## Diagnostics archive

The optional diagnostics export includes up to fourteen retained application log files and a small runtime report. It deliberately excludes the SQLite database, backups, game library records, and cover assets. Logs can contain exception details and local paths, so the UI warns users to review the archive before sharing it.
