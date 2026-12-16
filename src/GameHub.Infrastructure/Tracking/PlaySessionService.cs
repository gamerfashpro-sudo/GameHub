using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using Serilog;

namespace GameHub.Infrastructure.Tracking;

/// <summary>
/// Tracks the launched process and descendants that can be observed through the Windows
/// process snapshot API. Time spent idle on the desktop is excluded from recorded playtime.
/// </summary>
public sealed class PlaySessionService(
    IGameRepository games,
    IPlaySessionRepository sessions)
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan IdleThreshold = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<Guid, Task> _monitors = new();
    private readonly SemaphoreSlim _startGate = new(1, 1);

    public async Task StartTrackingAsync(
        Guid gameId,
        int processId,
        DateTimeOffset? processStartedAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (processId <= 0) throw new ArgumentOutOfRangeException(nameof(processId));
        await _startGate.WaitAsync(cancellationToken);
        try
        {
            if (await games.GetByIdAsync(gameId, cancellationToken) is null)
                throw new InvalidOperationException("The game no longer exists in the library.");

            var openSessions = await sessions.GetOpenSessionsAsync(cancellationToken);
            var alreadyTracked = openSessions.Any(candidate =>
                candidate.ProcessId == processId &&
                ((candidate.ProcessStartedAtUtc is null && processStartedAtUtc is null) ||
                 (candidate.ProcessStartedAtUtc is { } existingStart && processStartedAtUtc is { } incomingStart &&
                  Math.Abs((existingStart - incomingStart).TotalSeconds) <= 2)));
            if (alreadyTracked) return;

            var startedAt = processStartedAtUtc ?? DateTimeOffset.UtcNow;
            var session = new PlaySession(gameId, startedAt, processId, processStartedAtUtc);
            await sessions.AddAsync(session, cancellationToken);
            StartMonitor(session);
        }
        finally
        {
            _startGate.Release();
        }
    }

    public async Task AddManualCorrectionAsync(
        Guid gameId,
        DateTimeOffset startedAtUtc,
        long durationSeconds,
        CancellationToken cancellationToken = default)
    {
        if (durationSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), "Duration must be greater than zero.");

        var game = await games.GetByIdAsync(gameId, cancellationToken)
            ?? throw new InvalidOperationException("The game no longer exists in the library.");
        var session = PlaySession.CreateManualCorrection(gameId, startedAtUtc, durationSeconds);
        game.RecordPlaytime(durationSeconds, session.EndedAtUtc!.Value);
        await sessions.AddManualWithGameAsync(session, game, cancellationToken);
    }

    public async Task ResumeOpenSessionsAsync(CancellationToken cancellationToken = default)
    {
        var openSessions = await sessions.GetOpenSessionsAsync(cancellationToken);
        foreach (var session in openSessions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsSameProcessStillRunning(session))
            {
                StartMonitor(session);
                continue;
            }

            // We cannot reconstruct descendant identities or user activity while GameHub was closed.
            // Unknown downtime is excluded instead of being guessed.
            session.MarkInterrupted();
            await sessions.UpdateAsync(session, cancellationToken);
        }
    }

    private void StartMonitor(PlaySession session)
    {
        var startSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_monitors.TryAdd(session.Id, startSignal.Task))
        {
            Log.Debug("A monitor already exists for play session {SessionId}; duplicate start ignored.", session.Id);
            return;
        }

        // Reserve the dictionary slot before creating the monitor. The gate prevents the
        // monitor from completing and removing the reservation before its real task is stored.
        var monitor = MonitorAfterStartSignalAsync(session, startSignal.Task);
        _monitors[session.Id] = monitor;
        startSignal.SetResult();
    }

    private async Task MonitorAfterStartSignalAsync(PlaySession session, Task startSignal)
    {
        await startSignal.ConfigureAwait(false);
        await MonitorAndFinalizeAsync(session).ConfigureAwait(false);
    }

    private static bool IsSameProcessStillRunning(PlaySession session)
    {
        if (session.ProcessId is null || session.ProcessStartedAtUtc is null) return false;

        try
        {
            using var process = Process.GetProcessById(session.ProcessId.Value);
            if (process.HasExited) return false;
            var actualStart = new DateTimeOffset(process.StartTime.ToUniversalTime());
            return Math.Abs((actualStart - session.ProcessStartedAtUtc.Value).TotalSeconds) <= 2;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private async Task MonitorAndFinalizeAsync(PlaySession session)
    {
        try
        {
            if (session.ProcessId is null) return;
            var tracked = new Dictionary<int, DateTimeOffset>();
            var rootStart = session.ProcessStartedAtUtc ?? GetProcessStartUtc(session.ProcessId.Value);
            if (rootStart is null)
            {
                session.MarkInterrupted();
                await sessions.UpdateAsync(session);
                return;
            }
            tracked[session.ProcessId.Value] = rootStart.Value;

            var playtimeCounter = new PlaytimeCounter(TimeSpan.FromSeconds(PollInterval.TotalSeconds * 2));
            var previousSample = DateTimeOffset.UtcNow;
            while (true)
            {
                await Task.Delay(PollInterval).ConfigureAwait(false);
                var now = DateTimeOffset.UtcNow;
                var elapsed = Math.Clamp((now - previousSample).TotalSeconds, 0, PollInterval.TotalSeconds * 2);
                previousSample = now;

                var processSnapshot = GetProcessSnapshot();
                AddObservedDescendants(tracked, processSnapshot);
                var aliveProcesses = GetAliveTrackedProcessIds(tracked);
                var userIsIdleAwayFromGame = IsUserIdle(IdleThreshold) && !IsTrackedProcessForeground(aliveProcesses);
                playtimeCounter.AddSample(TimeSpan.FromSeconds(elapsed), userIsIdleAwayFromGame);
                if (aliveProcesses.Count == 0) break;
            }

            var endedAt = DateTimeOffset.UtcNow;
            session.CompleteTracked(endedAt, playtimeCounter.TotalSeconds);
            var game = await games.GetByIdAsync(session.GameId);
            if (game is null)
            {
                await sessions.UpdateAsync(session);
                return;
            }
            game.RecordPlaytime(session.DurationSeconds, endedAt);
            await sessions.CompleteWithGameAsync(session, game);
        }
        catch (OperationCanceledException)
        {
            // The persisted open session is reconciled on the next launch.
            throw;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to monitor or finalize play session {SessionId}.", session.Id);
        }
        finally
        {
            _monitors.TryRemove(session.Id, out _);
        }
    }

    private static DateTimeOffset? GetProcessStartUtc(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.HasExited) return null;
            return new DateTimeOffset(process.StartTime.ToUniversalTime());
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    private static void AddObservedDescendants(
        Dictionary<int, DateTimeOffset> tracked,
        IReadOnlyList<ProcessSnapshotEntry> snapshot)
    {
        if (snapshot.Count == 0 || tracked.Count == 0) return;
        var liveTrackedParents = GetAliveTrackedProcessIds(tracked);
        if (liveTrackedParents.Count == 0) return;

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var entry in snapshot)
            {
                if (tracked.ContainsKey(entry.ProcessId) || !liveTrackedParents.Contains(entry.ParentProcessId)) continue;
                var start = GetProcessStartUtc(entry.ProcessId);
                if (start is null) continue;
                tracked[entry.ProcessId] = start.Value;
                liveTrackedParents.Add(entry.ProcessId);
                changed = true;
            }
        }
    }

    private static HashSet<int> GetAliveTrackedProcessIds(IReadOnlyDictionary<int, DateTimeOffset> tracked)
    {
        var alive = new HashSet<int>();
        foreach (var (processId, expectedStart) in tracked)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                if (process.HasExited) continue;
                var actualStart = new DateTimeOffset(process.StartTime.ToUniversalTime());
                if (Math.Abs((actualStart - expectedStart).TotalSeconds) <= 2)
                    alive.Add(processId);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // The process has exited or is no longer inspectable.
            }
        }
        return alive;
    }

    private static bool IsUserIdle(TimeSpan threshold)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return false;
        var idleMilliseconds = unchecked((uint)Environment.TickCount) - info.Time;
        return idleMilliseconds >= threshold.TotalMilliseconds;
    }

    private static bool IsTrackedProcessForeground(IReadOnlySet<int> trackedProcessIds)
    {
        if (!OperatingSystem.IsWindows() || trackedProcessIds.Count == 0) return false;
        var foregroundWindow = GetForegroundWindow();
        if (foregroundWindow == IntPtr.Zero) return false;
        _ = GetWindowThreadProcessId(foregroundWindow, out var processId);
        return processId <= int.MaxValue && trackedProcessIds.Contains((int)processId);
    }

    private static IReadOnlyList<ProcessSnapshotEntry> GetProcessSnapshot()
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<ProcessSnapshotEntry>();
        var handle = CreateToolhelp32Snapshot(SnapshotProcess, 0);
        if (handle == InvalidHandleValue) return Array.Empty<ProcessSnapshotEntry>();
        try
        {
            var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            var result = new List<ProcessSnapshotEntry>();
            if (!Process32First(handle, ref entry)) return result;
            do
            {
                result.Add(new ProcessSnapshotEntry(entry.ProcessId, entry.ParentProcessId));
                entry.Size = (uint)Marshal.SizeOf<ProcessEntry32>();
            } while (Process32Next(handle, ref entry));
            return result;
        }
        finally { CloseHandle(handle); }
    }

    private static readonly IntPtr InvalidHandleValue = new(-1);
    private const uint SnapshotProcess = 0x00000002;

    private readonly record struct ProcessSnapshotEntry(int ProcessId, int ParentProcessId);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct ProcessEntry32
    {
        public uint Size;
        public uint Usage;
        public int ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public int ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExecutableFile;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
