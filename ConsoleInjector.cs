using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WF2AmpBridge;

internal static class ConsoleInjector
{
    public static void SendLine(int pid, string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        NativeMethods.FreeConsole();

        if (!NativeMethods.AttachConsole((uint)pid))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"AttachConsole({pid}) failed.");
        }

        try
        {
            var handle = NativeMethods.CreateFile(
                "CONIN$",
                NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE,
                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                IntPtr.Zero,
                NativeMethods.OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFile(CONIN$) failed.");
            }

            using (handle)
            {
                var events = BuildInputEvents(line);
                if (!NativeMethods.WriteConsoleInputW(handle, events, (uint)events.Length, out var written) || written != events.Length)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "WriteConsoleInputW failed.");
                }
            }
        }
        finally
        {
            NativeMethods.FreeConsole();
        }
    }

    private static NativeMethods.INPUT_RECORD[] BuildInputEvents(string line)
    {
        var records = new List<NativeMethods.INPUT_RECORD>(line.Length * 2 + 2);

        foreach (var ch in line)
        {
            records.Add(CreateKeyEvent(true, ch));
            records.Add(CreateKeyEvent(false, ch));
        }

        records.Add(CreateKeyEvent(true, '\r', NativeMethods.VK_RETURN));
        records.Add(CreateKeyEvent(false, '\r', NativeMethods.VK_RETURN));
        return records.ToArray();
    }

    private static NativeMethods.INPUT_RECORD CreateKeyEvent(bool keyDown, char ch, ushort? virtualKey = null)
    {
        return new NativeMethods.INPUT_RECORD
        {
            EventType = NativeMethods.KEY_EVENT,
            KeyEvent = new NativeMethods.KEY_EVENT_RECORD
            {
                bKeyDown = keyDown,
                wRepeatCount = 1,
                wVirtualKeyCode = virtualKey ?? 0,
                wVirtualScanCode = 0,
                UnicodeChar = ch,
                dwControlKeyState = 0
            }
        };
    }
}
