using System.Diagnostics;

namespace WF2AmpBridge;

internal static class ParentBridge
{
    public static async Task<int> RunAsync(CommandLineOptions options, LaunchResult? launchResult, CancellationToken cancellationToken)
    {
        if (options.Pid is null)
        {
            throw new ArgumentException("Bridge/follow requires --pid <id>.");
        }

        var currentExe = Environment.ProcessPath ?? throw new InvalidOperationException("Unable to resolve current executable path.");
        var currentDir = Path.GetDirectoryName(currentExe) ?? AppContext.BaseDirectory;
        var workerPath = Path.Combine(currentDir, "WF2ConsoleWorker.exe");

        EnsureWorkerCopy(currentExe, workerPath);

        var workerArgs = BuildWorkerArgs(options.Pid.Value, options.Bridge, options.DumpExisting);

        var psi = new ProcessStartInfo
        {
            FileName = workerPath,
            Arguments = workerArgs,
            WorkingDirectory = currentDir,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var worker = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start worker process.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var pumpStdout = PumpAsync(worker.StandardOutput, Console.Out, cts.Token);
        var pumpStderr = PumpAsync(worker.StandardError, Console.Error, cts.Token);

        Task pumpInput = Task.CompletedTask;
        if (options.Bridge)
        {
            pumpInput = PumpAsync(Console.In, worker.StandardInput, cts.Token, closeWriterOnComplete: true);
        }
        else
        {
            worker.StandardInput.Close();
        }

        var workerExitTask = WaitForWorkerExitAsync(worker, cts.Token);
        var serverExitTask = WaitForServerExitAsync(options.Pid.Value, cts.Token);

        var completed = await Task.WhenAny(workerExitTask, serverExitTask);

        if (completed == serverExitTask)
        {
            await Console.Error.WriteLineAsync($"[bridge] Wreckfest 2 PID {options.Pid.Value} exited; shutting down bridge.");
            cts.Cancel();
            await StopWorkerAsync(worker);
            await ObserveTaskAsync(serverExitTask);
        }
        else
        {
            cts.Cancel();
            await ObserveTaskAsync(workerExitTask);
        }

        await Task.WhenAll(ObserveTaskAsync(pumpStdout), ObserveTaskAsync(pumpStderr), ObserveTaskAsync(pumpInput));
        return worker.HasExited ? worker.ExitCode : 0;
    }

    private static async Task<int> WaitForWorkerExitAsync(Process worker, CancellationToken cancellationToken)
    {
        await worker.WaitForExitAsync(cancellationToken);
        return worker.ExitCode;
    }

    private static async Task WaitForServerExitAsync(int pid, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (ArgumentException)
        {
            // already exited
        }
    }

    private static async Task StopWorkerAsync(Process worker)
    {
        try
        {
            if (!worker.HasExited)
            {
                worker.StandardInput.Close();
            }
        }
        catch
        {
        }

        try
        {
            if (!worker.HasExited)
            {
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await worker.WaitForExitAsync(timeoutCts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
        }

        try
        {
            if (!worker.HasExited)
            {
                worker.Kill(entireProcessTree: true);
                await worker.WaitForExitAsync();
            }
        }
        catch
        {
        }
    }

    private static async Task ObserveTaskAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static void EnsureWorkerCopy(string currentExe, string workerPath)
    {
        var sourceInfo = new FileInfo(currentExe);
        var shouldCopy = true;

        if (File.Exists(workerPath))
        {
            var workerInfo = new FileInfo(workerPath);
            shouldCopy = workerInfo.Length != sourceInfo.Length || workerInfo.LastWriteTimeUtc != sourceInfo.LastWriteTimeUtc;
        }

        if (shouldCopy)
        {
            File.Copy(currentExe, workerPath, overwrite: true);

            CopySiblingIfExists(currentExe, workerPath, ".dll");
            CopySiblingIfExists(currentExe, workerPath, ".deps.json");
            CopySiblingIfExists(currentExe, workerPath, ".runtimeconfig.json");
            CopySiblingIfExists(currentExe, workerPath, ".pdb");
        }
    }

    private static void CopySiblingIfExists(string sourceExe, string targetExe, string extension)
    {
        var sourcePath = Path.ChangeExtension(sourceExe, extension);
        if (!File.Exists(sourcePath))
        {
            return;
        }

        var targetPath = Path.ChangeExtension(targetExe, extension);
        File.Copy(sourcePath, targetPath, overwrite: true);
    }

    private static string BuildWorkerArgs(int pid, bool bridge, bool dumpExisting)
    {
        var args = $"--worker --pid {pid}";
        args += bridge ? " --bridge" : " --follow";
        if (dumpExisting)
        {
            args += " --dump-existing";
        }
        return args;
    }

    private static async Task PumpAsync(TextReader reader, TextWriter writer, CancellationToken cancellationToken, bool closeWriterOnComplete = false)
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

                await writer.WriteLineAsync(line);
                await writer.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (closeWriterOnComplete)
            {
                writer.Close();
            }
        }
    }
}
