using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WF2AmpBridge;

internal sealed class JobObjectManager : IDisposable
{
    private SafeFileHandle? _handle;

    private JobObjectManager(SafeFileHandle handle)
    {
        _handle = handle;
    }

    public static JobObjectManager Create(string? name = null, bool killOnJobClose = false)
    {
        var handle = NativeMethods.CreateJobObjectW(IntPtr.Zero, name);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObjectW failed.");
        }

        var manager = new JobObjectManager(handle);
        if (killOnJobClose)
        {
            manager.EnableKillOnJobClose();
        }

        return manager;
    }

    public void AssignProcess(IntPtr processHandle)
    {
        if (_handle is null || _handle.IsInvalid)
        {
            throw new ObjectDisposedException(nameof(JobObjectManager));
        }

        if (!NativeMethods.AssignProcessToJobObject(_handle, processHandle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "AssignProcessToJobObject failed.");
        }
    }

    public void EnableKillOnJobClose()
    {
        if (_handle is null || _handle.IsInvalid)
        {
            throw new ObjectDisposedException(nameof(JobObjectManager));
        }

        var info = new NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags = NativeMethods.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        var length = Marshal.SizeOf<NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        var ptr = Marshal.AllocHGlobal(length);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (!NativeMethods.SetInformationJobObject(
                    _handle,
                    NativeMethods.JOBOBJECTINFOCLASS.JobObjectExtendedLimitInformation,
                    ptr,
                    (uint)length))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject failed.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public void Dispose()
    {
        _handle?.Dispose();
        _handle = null;
    }
}
