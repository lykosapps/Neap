using System.ComponentModel;
using System.Diagnostics;
using Neap.Core.Firmware;
using Neap.Core.Pretend;

namespace Neap.Services;

/// <summary>
/// Watches for Turtle Beach Swarm II while Neap is in front, and offers to
/// close it so it does not compete with Neap for the headset.
/// </summary>
/// <remarks>
/// Checking lists every running process, so it runs off the UI thread and only
/// while a Neap window is in front (never while Neap sits in the notification
/// area). Closing asks Swarm II's windows to close cleanly first and only
/// terminates processes that stay behind; any elevated service that refuses
/// leaves <see cref="CloseFailed"/> set so the notice says so.
/// </remarks>
public sealed class SwarmService : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan GracefulWait = TimeSpan.FromMilliseconds(1500);

    private readonly Func<IReadOnlyCollection<string>> _programs;
    private readonly Func<IReadOnlyList<string>> _close;
    private readonly IDisposable _timer;
    private bool _checking;

    public SwarmService(Func<IReadOnlyCollection<string>> programs, Func<IReadOnlyList<string>> close)
    {
        _programs = programs;
        _close = close;
        WindowPresence.Changed += OnPresence;
        _timer = Platform.Current.Ui.Every(Every, () =>
        {
            if (WindowPresence.InFront) _ = Check();
        });
    }

    /// <summary>Whether Swarm II is running, or whether closing it started or finished, changed.</summary>
    public event Action? Changed;

    /// <summary>Whether any Swarm II process was seen running on the last check.</summary>
    public bool Running { get; private set; }

    /// <summary>Whether Neap is currently trying to close Swarm II.</summary>
    public bool Closing { get; private set; }

    /// <summary>Whether the last attempt to close Swarm II left processes behind.</summary>
    public bool CloseFailed { get; private set; }

    private void OnPresence()
    {
        if (WindowPresence.InFront) _ = Check();
    }

    /// <summary>Checks once off the UI thread whether Swarm II is running.</summary>
    public async Task Check()
    {
        if (_checking || Closing) return;
        _checking = true;
        try
        {
            bool running = await Task.Run(() => FirmwareEdit.SwarmIn(_programs()));
            bool changed = running != Running || (!running && CloseFailed);
            Running = running;
            if (!running) CloseFailed = false;
            if (changed) Changed?.Invoke();
        }
        catch (Exception ex)
        {
            AppLog.Write($"swarm: could not check whether Swarm II is running: {ex.Message}");
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>Closes Swarm II's processes and checks again whether any remain.</summary>
    public async Task Close()
    {
        if (Closing) return;
        Closing = true;
        CloseFailed = false;
        Changed?.Invoke();
        AppLog.Write("swarm: closing Swarm II");
        try
        {
            var failed = await Task.Run(_close);
            bool stillRunning = await Task.Run(() => FirmwareEdit.SwarmIn(_programs()));
            Running = stillRunning;
            CloseFailed = stillRunning || failed.Count > 0;
            if (CloseFailed)
            {
                string detail = failed.Count > 0 ? string.Join(", ", failed) : "still running";
                AppLog.Write($"swarm: could not close all of Swarm II ({detail})");
            }
            else
            {
                AppLog.Write("swarm: Swarm II closed");
            }
        }
        catch (Exception ex)
        {
            CloseFailed = true;
            AppLog.Write($"swarm: could not close Swarm II: {ex.Message}");
        }
        finally
        {
            Closing = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Stops every Swarm II process in the pretend environment.</summary>
    public static IReadOnlyList<string> ClosePretend(PretendWindows windows)
    {
        foreach (string name in windows.Programs().Where(FirmwareEdit.IsSwarm).ToList())
            windows.Stop(name);
        return [];
    }

    /// <summary>Closes every Swarm II process on this PC, returning the names of any that could not be closed.</summary>
    public static IReadOnlyList<string> CloseProcesses()
    {
        var all = Process.GetProcesses();
        var matching = new List<Process>();
        try
        {
            foreach (var process in all)
            {
                if (FirmwareEdit.IsSwarm(process.ProcessName)) matching.Add(process);
                else process.Dispose();
            }

            foreach (var process in matching)
            {
                try { process.CloseMainWindow(); }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
            }

            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < GracefulWait && matching.Any(IsRunning))
                Thread.Sleep(100);

            var failed = new List<string>();
            foreach (var process in matching)
            {
                if (!IsRunning(process)) continue;
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(1000);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or UnauthorizedAccessException)
                {
                    if (IsRunning(process)) failed.Add(process.ProcessName);
                }
            }

            return failed.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        finally
        {
            foreach (var process in matching) process.Dispose();
        }
    }

    private static bool IsRunning(Process process)
    {
        try { return !process.HasExited; }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { return false; }
    }

    public void Dispose()
    {
        WindowPresence.Changed -= OnPresence;
        _timer.Dispose();
    }
}
