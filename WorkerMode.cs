namespace WF2AmpBridge;

internal static class WorkerMode
{
    public static async Task<int> RunAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        if (options.Pid is null)
        {
            throw new ArgumentException("Worker mode requires --pid <id>.");
        }

        using var capturedIo = StandardIoCapture.Capture();
        using var follower = new Wf2ConsoleFollower(options.Pid.Value, capturedIo.Output, capturedIo.Error);

        follower.Attach();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var followerTask = follower.RunAsync(options.DumpExisting, cts.Token);

        Task? inputTask = null;
        if (options.Bridge)
        {
            inputTask = ForwardInputAsync(follower, capturedIo.Input, capturedIo.Error, cts.Token);
        }

        if (inputTask is null)
        {
            await followerTask;
        }
        else
        {
            await Task.WhenAny(followerTask, inputTask);
            cts.Cancel();
            try
            {
                await Task.WhenAll(followerTask, inputTask);
            }
            catch (OperationCanceledException)
            {
            }
        }

        return 0;
    }

    private static async Task ForwardInputAsync(Wf2ConsoleFollower follower, TextReader input, TextWriter error, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await input.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                follower.SendLine(line);
            }
            catch (Exception ex)
            {
                await error.WriteLineAsync($"[worker] input forward failed: {ex.Message}");
            }
        }
    }
}
