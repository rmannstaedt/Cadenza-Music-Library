using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cadenza;

internal static class StartupScanWorkerPipe
{
    private const string NamePrefix = "Cadenza.StartupScan.";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static string CreateName() => NamePrefix + Guid.NewGuid().ToString("N");

    public static bool IsChannelName(string? name) => name is not null
        && name.StartsWith(NamePrefix, StringComparison.Ordinal)
        && Guid.TryParseExact(name.AsSpan(NamePrefix.Length), "N", out _);

    public static NamedPipeServerStream Listen(string name) =>
        new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options);

    public static NamedPipeClientStream ConnectTo(string name) =>
        new(".", name, PipeDirection.InOut, Options);

    public static bool IsChild(NamedPipeServerStream pipe, int processId) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientId) && clientId == (uint)processId;

    public static bool IsParent(NamedPipeClientStream pipe, int processId) =>
        processId > 0 && GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var serverId) && serverId == (uint)processId;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
}
