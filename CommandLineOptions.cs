namespace WF2AmpBridge;

internal sealed record CommandLineOptions(
    bool List,
    bool Launch,
    bool Follow,
    bool Bridge,
    bool DumpExisting,
    bool ShowHelp,
    bool IsWorker,
    int? Pid,
    string? Text,
    string? WorkingDir,
    string? LauncherBat,
    string? ServerExe,
    int StartupTimeoutMs)
{
    public static CommandLineOptions Parse(string[] args)
    {
        bool list = false;
        bool launch = false;
        bool follow = false;
        bool bridge = false;
        bool dumpExisting = false;
        bool showHelp = false;
        bool isWorker = false;
        int? pid = null;
        string? text = null;
        string? workingDir = null;
        string? launcherBat = null;
        string? serverExe = null;
        int startupTimeoutMs = 30000;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--list":
                    list = true;
                    break;
                case "--launch":
                    launch = true;
                    break;
                case "--follow":
                    follow = true;
                    break;
                case "--bridge":
                    bridge = true;
                    break;
                case "--dump-existing":
                    dumpExisting = true;
                    break;
                case "--help":
                case "-h":
                case "/?":
                    showHelp = true;
                    break;
                case "--worker":
                    isWorker = true;
                    break;
                case "--pid":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out var parsedPid))
                    {
                        throw new ArgumentException("Expected integer value after --pid");
                    }
                    pid = parsedPid;
                    break;
                case "--text":
                    if (i + 1 >= args.Length)
                    {
                        throw new ArgumentException("Expected text after --text");
                    }
                    text = args[++i];
                    break;
                case "--working-dir":
                    if (i + 1 >= args.Length)
                    {
                        throw new ArgumentException("Expected path after --working-dir");
                    }
                    workingDir = args[++i];
                    break;
                case "--launcher-bat":
                    if (i + 1 >= args.Length)
                    {
                        throw new ArgumentException("Expected file name or path after --launcher-bat");
                    }
                    launcherBat = args[++i];
                    break;
                case "--server-exe":
                    if (i + 1 >= args.Length)
                    {
                        throw new ArgumentException("Expected file name or path after --server-exe");
                    }
                    serverExe = args[++i];
                    break;
                case "--startup-timeout-ms":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out var timeoutMs) || timeoutMs <= 0)
                    {
                        throw new ArgumentException("Expected positive integer value after --startup-timeout-ms");
                    }
                    startupTimeoutMs = timeoutMs;
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {args[i]}");
            }
        }

        return new CommandLineOptions(list, launch, follow, bridge, dumpExisting, showHelp, isWorker, pid, text, workingDir, launcherBat, serverExe, startupTimeoutMs);
    }
}
