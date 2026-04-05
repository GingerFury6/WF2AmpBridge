using System.Text;

namespace WF2AmpBridge;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            var options = CommandLineOptions.Parse(args);

            if (options.ShowHelp)
            {
                PrintHelp();
                return 0;
            }

            if (options.IsWorker)
            {
                return await WorkerMode.RunAsync(options, CancellationToken.None);
            }

            if (options.List)
            {
                foreach (var candidate in ProcessLocator.FindCandidates())
                {
                    Console.WriteLine($"PID: {candidate.Pid} | Title: {candidate.Title}");
                }
                return 0;
            }

            int? pid = options.Pid;
            LaunchResult? launchResult = null;
            if (options.Launch)
            {
                launchResult = await Wf2Launcher.LaunchAndResolveAsync(options, Console.Error, CancellationToken.None);
                pid = launchResult.Pid;
                Console.WriteLine($"Launched Wreckfest 2 with PID {pid.Value}.");
            }
            else if (pid is null)
            {
                pid = ProcessLocator.ResolveSingleCandidatePid();
            }

            if (pid is null)
            {
                Console.Error.WriteLine("No unique Wreckfest2.exe process found. Use --list, pass --pid <id>, or use --launch.");
                launchResult?.Dispose();
                return 2;
            }

            if (!string.IsNullOrWhiteSpace(options.Text))
            {
                Console.WriteLine($"Target PID: {pid.Value}");
                Console.WriteLine($"Sending line: {options.Text}");
                ConsoleInjector.SendLine(pid.Value, options.Text!);
                Console.WriteLine("Done.");
                launchResult?.Dispose();
                return 0;
            }

            if (options.Follow || options.Bridge)
            {
                using (launchResult)
                {
                    return await ParentBridge.RunAsync(options with { Pid = pid }, launchResult, CancellationToken.None);
                }
            }

            launchResult?.Dispose();
            PrintHelp();
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("WF2AmpBridge v4.1.4");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  --list");
        Console.WriteLine("  --pid <id> --text \"message Hello racers\"");
        Console.WriteLine("  --pid <id> --follow [--dump-existing]");
        Console.WriteLine("  --pid <id> --bridge [--dump-existing]");
        Console.WriteLine("  --launch --bridge [--working-dir <path>] [--server-exe <path>] [--startup-timeout-ms <ms>] [--dump-existing]");
        Console.WriteLine("  --launch --follow [--working-dir <path>] [--server-exe <path>] [--startup-timeout-ms <ms>] [--dump-existing]");
        Console.WriteLine();
        Console.WriteLine("Notes:");
        Console.WriteLine("  --follow       Reads WF2 console output and prints it to stdout.");
        Console.WriteLine("  --bridge       Reads WF2 console output and also forwards stdin -> WF2 input.");
        Console.WriteLine("  --text         Sends one line to the WF2 console and exits.");
        Console.WriteLine("  --launch       Starts Wreckfest 2 directly via CreateProcessW with a full executable path, assigns it to a Windows job object,");
        Console.WriteLine("                 waits for the PID/window, then bridges it. Default working dir = current directory, default server exe = Wreckfest2.exe.");
        Console.WriteLine("  --launcher-bat Legacy fallback. If supplied, the older batch-launch path is used instead of direct launch.");
    }
}
