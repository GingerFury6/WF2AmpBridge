namespace WF2AmpBridge;

internal sealed class LaunchResult : IDisposable
{
    public int Pid { get; }
    public JobObjectManager? Job { get; }

    public LaunchResult(int pid, JobObjectManager? job = null)
    {
        Pid = pid;
        Job = job;
    }

    public void Dispose()
    {
        Job?.Dispose();
    }
}
