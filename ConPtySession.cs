using Microsoft.Win32.SafeHandles;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SshTabManager;

/// <summary>
/// Runs a process inside a Windows pseudo console. Events are raised on background threads.
/// </summary>
public sealed class ConPtySession : IDisposable
{
    private readonly object _gate = new();
    private readonly BlockingCollection<byte[]> _input = new();
    private IntPtr _console;
    private SafeProcessHandle? _process;
    private bool _started, _disposed;

    public event Action<byte[]>? OutputReceived;
    public event Action<uint>? Exited;

    public void Start(string executable, IReadOnlyList<string> arguments, int columns, int rows)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362))
            throw new PlatformNotSupportedException("ConPTY requires Windows 10 version 1903 or later.");
        if (_started || _disposed) throw new InvalidOperationException("The session cannot be started again.");
        _started = true;

        Check(CreatePipe(out var inputRead, out var inputWrite, IntPtr.Zero, 0));
        Check(CreatePipe(out var outputRead, out var outputWrite, IntPtr.Zero, 0));
        var attributes = IntPtr.Zero;
        var attributesReady = false;
        try
        {
            Marshal.ThrowExceptionForHR(CreatePseudoConsole(Size(columns, rows), inputRead, outputWrite, 0, out _console));

            nuint length = 0;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref length);
            attributes = Marshal.AllocHGlobal((int)length);
            Check(InitializeProcThreadAttributeList(attributes, 1, 0, ref length));
            attributesReady = true;
            Check(UpdateProcThreadAttribute(attributes, 0, PseudoConsoleAttribute, _console, IntPtr.Size, IntPtr.Zero, IntPtr.Zero));

            var startup = new STARTUPINFOEX { lpAttributeList = attributes };
            startup.StartupInfo.cb = Marshal.SizeOf<STARTUPINFOEX>();
            // Null std handles: otherwise the child may inherit the parent's console (e.g. "dotnet run").
            startup.StartupInfo.dwFlags = StartfUseStdHandles;

            var command = new StringBuilder(CommandLine.Build(executable, arguments));
            Check(CreateProcessW(executable, command, IntPtr.Zero, IntPtr.Zero, false, ExtendedStartupInfoPresent,
                IntPtr.Zero, null, ref startup, out var info));
            CloseHandle(info.hThread);
            _process = new SafeProcessHandle(info.hProcess, true);
        }
        catch
        {
            inputWrite.Dispose();
            outputRead.Dispose(); // before closing the console, so that it cannot block on output
            CloseConsole();
            throw;
        }
        finally
        {
            inputRead.Dispose();
            outputWrite.Dispose();
            if (attributesReady) DeleteProcThreadAttributeList(attributes);
            if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
        }

        var reader = StartThread(() => ReadLoop(outputRead));
        StartThread(() => WriteLoop(inputWrite));
        StartThread(() => WaitForExit(reader));
    }

    /// <summary>Queues input; never blocks the caller.</summary>
    public void Write(string text)
    {
        lock (_gate)
            if (!_disposed && !_input.IsAddingCompleted) _input.Add(Encoding.UTF8.GetBytes(text));
    }

    public void Resize(int columns, int rows)
    {
        lock (_gate)
            if (_console != IntPtr.Zero) ResizePseudoConsole(_console, Size(columns, rows));
    }

    /// <summary>Ends the process. The waiting thread then releases all handles.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_process is { IsClosed: false }) TerminateProcess(_process, 1);
            _input.CompleteAdding();
        }
    }

    // The pipes from CreatePipe are synchronous, hence isAsync: false and dedicated threads.
    private void ReadLoop(SafeFileHandle handle)
    {
        try
        {
            using var stream = new FileStream(handle, FileAccess.Read, 0, false);
            var buffer = new byte[16 * 1024];
            int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                OutputReceived?.Invoke(buffer[..count]);
        }
        catch (IOException) { } // broken pipe: the console was closed
    }

    private void WriteLoop(SafeFileHandle handle)
    {
        try
        {
            using var stream = new FileStream(handle, FileAccess.Write, 0, false);
            foreach (var bytes in _input.GetConsumingEnumerable()) stream.Write(bytes, 0, bytes.Length);
        }
        catch (IOException) { }
    }

    private void WaitForExit(Thread reader)
    {
        WaitForSingleObject(_process!, uint.MaxValue);
        GetExitCodeProcess(_process!, out var exitCode);
        CloseConsole();  // flushes the remaining output and ends the reader
        reader.Join();
        lock (_gate)
        {
            if (!_input.IsAddingCompleted) _input.CompleteAdding();
            _process!.Dispose();
        }
        Exited?.Invoke(exitCode);
    }

    private void CloseConsole()
    {
        IntPtr console;
        lock (_gate) { console = _console; _console = IntPtr.Zero; }
        // Outside the lock: may wait until the reader has drained the pipe.
        if (console != IntPtr.Zero) ClosePseudoConsole(console);
    }

    private static Thread StartThread(ThreadStart work)
    {
        var thread = new Thread(work) { IsBackground = true };
        thread.Start();
        return thread;
    }

    private static COORD Size(int columns, int rows) =>
        new() { X = (short)Math.Clamp(columns, 2, 1000), Y = (short)Math.Clamp(rows, 1, 1000) };

    private static void Check(bool success)
    {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private const nint PseudoConsoleAttribute = 0x00020016;
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const int StartfUseStdHandles = 0x00000100;

    [StructLayout(LayoutKind.Sequential)] private struct COORD { public short X; public short Y; }
    [StructLayout(LayoutKind.Sequential)] private struct STARTUPINFO
    {
        public int cb; public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] private struct STARTUPINFOEX { public STARTUPINFO StartupInfo; public IntPtr lpAttributeList; }
    [StructLayout(LayoutKind.Sequential)] private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public uint dwProcessId, dwThreadId; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, IntPtr attributes, uint size);
    [DllImport("kernel32.dll")] private static extern int CreatePseudoConsole(COORD size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);
    [DllImport("kernel32.dll")] private static extern int ResizePseudoConsole(IntPtr console, COORD size);
    [DllImport("kernel32.dll")] private static extern void ClosePseudoConsole(IntPtr console);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nuint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, nint attribute, IntPtr value, nint size, IntPtr previous, IntPtr returnSize);
    [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string application, StringBuilder commandLine, IntPtr processAttributes,
        IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string? directory,
        ref STARTUPINFOEX startup, out PROCESS_INFORMATION information);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(SafeProcessHandle handle, out uint exitCode);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(SafeProcessHandle handle, uint exitCode);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
