using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace WF2AmpBridge;

internal static class Wf2Launcher
{
    public static async Task<LaunchResult> LaunchAndResolveAsync(CommandLineOptions options, TextWriter log, CancellationToken cancellationToken)
    {
        return string.IsNullOrWhiteSpace(options.LauncherBat)
            ? await LaunchDirectAsync(options, log, cancellationToken)
            : await LaunchViaBatchAsync(options, log, cancellationToken);
    }

    private static async Task<LaunchResult> LaunchDirectAsync(CommandLineOptions options, TextWriter log, CancellationToken cancellationToken)
    {
        var workingDir = Path.GetFullPath(options.WorkingDir ?? Environment.CurrentDirectory);
        var serverExeName = string.IsNullOrWhiteSpace(options.ServerExe)
            ? "Wreckfest2.exe"
            : options.ServerExe!;

        var serverExePath = Path.IsPathRooted(serverExeName)
            ? serverExeName
            : Path.Combine(workingDir, serverExeName);

        if (!Directory.Exists(workingDir))
        {
            throw new DirectoryNotFoundException($"Working directory not found: {workingDir}");
        }

        if (!File.Exists(serverExePath))
        {
            throw new FileNotFoundException($"Wreckfest2 executable not found: {serverExePath}");
        }

        EnsureSteamAppId(workingDir);

        await log.WriteLineAsync($"[launcher] Working directory: {workingDir}");
        await log.WriteLineAsync($"[launcher] Direct executable: {serverExePath}");

        var commandLine = new StringBuilder();
        commandLine.Append('"').Append(serverExePath).Append('"');
        commandLine.Append(" --server --save-dir=.\\server_data");

        var si = new NativeMethods.STARTUPINFO
        {
            cb = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.STARTUPINFO>()
        };

        if (!NativeMethods.CreateProcessW(
                serverExePath,
                commandLine,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                NativeMethods.CREATE_NEW_CONSOLE,
                IntPtr.Zero,
                workingDir,
                ref si,
                out var pi))
        {
            throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(), "CreateProcessW failed while launching Wreckfest2.exe.");
        }

        JobObjectManager? job = null;
        try
        {
            var pid = unchecked((int)pi.dwProcessId);
            await log.WriteLineAsync($"[launcher] CreateProcessW launched PID {pid}.");

            job = JobObjectManager.Create($"WF2AmpBridge-{pid}", killOnJobClose: false);
            job.AssignProcess(pi.hProcess);
            await log.WriteLineAsync($"[launcher] Assigned PID {pid} to job object.");

            await WaitForConsoleWindowAsync(pid, options.StartupTimeoutMs, log, cancellationToken);
            return new LaunchResult(pid, job);
        }
        catch
        {
            job?.Dispose();
            throw;
        }
        finally
        {
            NativeMethods.CloseHandle(pi.hThread);
            NativeMethods.CloseHandle(pi.hProcess);
        }
    }

    private static async Task<LaunchResult> LaunchViaBatchAsync(CommandLineOptions options, TextWriter log, CancellationToken cancellationToken)
    {
        var workingDir = Path.GetFullPath(options.WorkingDir ?? Environment.CurrentDirectory);
        var launcherBat = options.LauncherBat!;

        var launcherPath = Path.IsPathRooted(launcherBat)
            ? launcherBat
            : Path.Combine(workingDir, launcherBat);

        if (!Directory.Exists(workingDir))
        {
            throw new DirectoryNotFoundException($"Working directory not found: {workingDir}");
        }

        if (!File.Exists(launcherPath))
        {
            throw new FileNotFoundException($"Launcher batch not found: {launcherPath}");
        }

        var before = ProcessLocator.GetRunningPids();

        await log.WriteLineAsync($"[launcher] Working directory: {workingDir}");
        await log.WriteLineAsync($"[launcher] Launcher batch: {launcherPath}");

        var psi = new ProcessStartInfo
        {
            FileName = @"C:\Windows\System32\cmd.exe",
            Arguments = $"/c call \"{launcherPath}\"",
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var launcher = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start launcher batch.");

        _ = ConsumeLauncherStreamAsync("stdout", launcher.StandardOutput, log, cancellationToken);
        _ = ConsumeLauncherStreamAsync("stderr", launcher.StandardError, log, cancellationToken);

        var deadline = DateTime.UtcNow.AddMilliseconds(options.StartupTimeoutMs);
        ProcessCandidate? newestFallback = null;

        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var candidates = ProcessLocator.FindNewCandidates(before)
                .OrderByDescending(c => c.StartTimeUtc)
                .ToArray();

            if (candidates.Length > 0)
            {
                newestFallback = candidates[0];

                var withWindow = candidates.FirstOrDefault(c => c.HasWindow);
                if (withWindow is not null)
                {
                    await log.WriteLineAsync($"[launcher] Selected PID {withWindow.Pid} ({withWindow.Title}).");
                    return new LaunchResult(withWindow.Pid);
                }
            }

            await Task.Delay(250, cancellationToken);
        }

        if (newestFallback is not null)
        {
            await log.WriteLineAsync($"[launcher] Falling back to PID {newestFallback.Pid} without window title.");
            return new LaunchResult(newestFallback.Pid);
        }

        throw new TimeoutException($"Timed out after {options.StartupTimeoutMs} ms waiting for a new Wreckfest2.exe process.");
    }

    private static void EnsureSteamAppId(string workingDir)
    {
        var appIdPath = Path.Combine(workingDir, "steam_appid.txt");
        if (!File.Exists(appIdPath))
        {
            File.WriteAllText(appIdPath, "1203190\r\n", Encoding.ASCII);
        }
    }

    private static async Task WaitForConsoleWindowAsync(int pid, int startupTimeoutMs, TextWriter log, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(startupTimeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var match = ProcessLocator.FindCandidates().FirstOrDefault(c => c.Pid == pid && c.HasWindow);
            if (match is not null)
            {
                await log.WriteLineAsync($"[launcher] PID {pid} exposed window title: {match.Title}");
                return;
            }

            await Task.Delay(250, cancellationToken);
        }

        if (ProcessLocator.GetRunningPids().Contains(pid))
        {
            await log.WriteLineAsync($"[launcher] PID {pid} did not expose a window title before timeout; continuing anyway.");
            return;
        }

        throw new TimeoutException($"Timed out after {startupTimeoutMs} ms waiting for launched Wreckfest2.exe PID {pid} to become visible.");
    }

    private static async Task ConsumeLauncherStreamAsync(string name, StreamReader reader, TextWriter log, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    break;
                }

                if (!string.IsNullOrWhiteSpace(line))
                {
                    await log.WriteLineAsync($"[launcher:{name}] {line}");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await log.WriteLineAsync($"[launcher:{name}] reader failed: {ex.Message}");
        }
    }
}
