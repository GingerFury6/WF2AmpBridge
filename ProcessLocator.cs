using System.Diagnostics;

namespace WF2AmpBridge;

internal static class ProcessLocator
{
    public static IReadOnlyList<ProcessCandidate> FindCandidates()
    {
        var results = new List<ProcessCandidate>();

        foreach (var process in Process.GetProcessesByName("Wreckfest2"))
        {
            try
            {
                if (process.HasExited)
                {
                    continue;
                }

                var rawTitle = process.MainWindowTitle;
                var hasWindow = !string.IsNullOrWhiteSpace(rawTitle);
                var title = hasWindow ? rawTitle : process.ProcessName;

                DateTime startTimeUtc;
                try
                {
                    startTimeUtc = process.StartTime.ToUniversalTime();
                }
                catch
                {
                    startTimeUtc = DateTime.MinValue;
                }

                results.Add(new ProcessCandidate(process.Id, title, startTimeUtc, hasWindow));
            }
            finally
            {
                process.Dispose();
            }
        }

        return results.OrderBy(p => p.Pid).ToArray();
    }

    public static ProcessCandidate? FindCandidateByPid(int pid)
    {
        return FindCandidates().FirstOrDefault(c => c.Pid == pid);
    }

    public static HashSet<int> GetRunningPids()
    {
        return FindCandidates().Select(c => c.Pid).ToHashSet();
    }

    public static IReadOnlyList<ProcessCandidate> FindNewCandidates(HashSet<int> before)
    {
        return FindCandidates().Where(c => !before.Contains(c.Pid)).ToArray();
    }

    public static int? ResolveSingleCandidatePid()
    {
        var candidates = FindCandidates();
        return candidates.Count == 1 ? candidates[0].Pid : null;
    }
}

internal sealed record ProcessCandidate(int Pid, string Title, DateTime StartTimeUtc, bool HasWindow);
