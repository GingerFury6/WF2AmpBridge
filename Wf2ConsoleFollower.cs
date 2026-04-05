using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace WF2AmpBridge;

internal sealed class Wf2ConsoleFollower : IDisposable
{
    private readonly int _pid;
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly int _pollIntervalMs;
    private SafeFileHandle? _conOutHandle;
    private SafeFileHandle? _conInHandle;
    private int _nextRowToEmit = -1;

    public Wf2ConsoleFollower(int pid, TextWriter output, TextWriter error, int pollIntervalMs = 150)
    {
        _pid = pid;
        _output = output;
        _error = error;
        _pollIntervalMs = pollIntervalMs;
    }

    public void Attach()
    {
        NativeMethods.FreeConsole();

        if (!NativeMethods.AttachConsole((uint)_pid))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"AttachConsole({_pid}) failed.");
        }

        var conOut = NativeMethods.CreateFile(
            "CONOUT$",
            NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE,
            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
            IntPtr.Zero,
            NativeMethods.OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (conOut.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFile(CONOUT$) failed.");
        }

        var conIn = NativeMethods.CreateFile(
            "CONIN$",
            NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE,
            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
            IntPtr.Zero,
            NativeMethods.OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (conIn.IsInvalid)
        {
            conOut.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFile(CONIN$) failed.");
        }

        _conOutHandle = conOut;
        _conInHandle = conIn;
    }

    public void SendLine(string line)
    {
        if (_conInHandle is null || _conInHandle.IsInvalid || string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        var events = BuildInputEvents(line);
        if (!NativeMethods.WriteConsoleInputW(_conInHandle, events, (uint)events.Length, out var written) || written != events.Length)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "WriteConsoleInputW failed.");
        }
    }

    public async Task RunAsync(bool dumpExisting, CancellationToken cancellationToken)
    {
        if (_conOutHandle is null)
        {
            throw new InvalidOperationException("Follower not attached.");
        }

        if (!NativeMethods.GetConsoleScreenBufferInfo(_conOutHandle, out var info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetConsoleScreenBufferInfo failed.");
        }

        var initialLastCompletedRow = GetLastCompletedRow(info);
        _nextRowToEmit = dumpExisting ? info.srWindow.Top : initialLastCompletedRow + 1;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (!NativeMethods.GetConsoleScreenBufferInfo(_conOutHandle, out info))
            {
                await _error.WriteLineAsync("[worker] GetConsoleScreenBufferInfo failed during follow loop.");
                break;
            }

            var lastCompletedRow = GetLastCompletedRow(info);
            if (lastCompletedRow >= _nextRowToEmit)
            {
                await EmitRowsAsync(_nextRowToEmit, lastCompletedRow, cancellationToken);
                _nextRowToEmit = lastCompletedRow + 1;
            }

            await Task.Delay(_pollIntervalMs, cancellationToken);
        }
    }

    private static int GetLastCompletedRow(NativeMethods.CONSOLE_SCREEN_BUFFER_INFO info)
    {
        return info.dwCursorPosition.X == 0
            ? Math.Max(0, info.dwCursorPosition.Y - 1)
            : Math.Max(0, info.dwCursorPosition.Y - 1);
    }

    private async Task EmitRowsAsync(int startRow, int endRow, CancellationToken cancellationToken)
    {
        if (_conOutHandle is null)
        {
            return;
        }

        for (var row = startRow; row <= endRow; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!NativeMethods.GetConsoleScreenBufferInfo(_conOutHandle, out var info))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "GetConsoleScreenBufferInfo failed while emitting rows.");
            }

            var width = info.dwSize.X;
            if (width <= 0)
            {
                continue;
            }

            var buffer = new StringBuilder(width);
            if (!NativeMethods.ReadConsoleOutputCharacterW(
                    _conOutHandle,
                    buffer,
                    (uint)width,
                    new NativeMethods.COORD(0, (short)row),
                    out var charsRead))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"ReadConsoleOutputCharacterW failed for row {row}.");
            }

            var text = buffer.ToString(0, (int)charsRead).TrimEnd('\0', ' ');
            if (text.Length == 0)
            {
                continue;
            }

            await _output.WriteLineAsync(text);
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

    public void Dispose()
    {
        _conOutHandle?.Dispose();
        _conOutHandle = null;
        _conInHandle?.Dispose();
        _conInHandle = null;
        NativeMethods.FreeConsole();
    }
}
