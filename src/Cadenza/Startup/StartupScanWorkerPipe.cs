using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cadenza;

// Creates the private startup scan channel and verifies the process at each endpoint.
internal static class StartupScanWorkerPipe
{
    private const string NamePrefix = "Cadenza.StartupScan.";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    // Creates a fresh channel identity for one startup worker run.
    public static string CreateName() => NamePrefix + Guid.NewGuid().ToString("N");

    // Validates the expected Cadenza namespace and unique suffix for a worker channel.
    public static bool IsChannelName(string? name) => name is not null
        && name.StartsWith(NamePrefix, StringComparison.Ordinal)
        && Guid.TryParseExact(name.AsSpan(NamePrefix.Length), "N", out _);

    // Starts a single-client channel restricted to the current Windows user.
    public static NamedPipeServerStream Listen(string name) =>
        new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options);

    // Connects the worker to the named channel on the same workstation.
    public static NamedPipeClientStream ConnectTo(string name) =>
        new(".", name, PipeDirection.InOut, Options);

    // Verifies that the process connected to the server end is the child the parent launched.
    public static bool IsChild(NamedPipeServerStream pipe, int processId) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientId) && clientId == (uint)processId;

    // Verifies that the worker is connected to the expected parent process before accepting its grant.
    public static bool IsParent(NamedPipeClientStream pipe, int processId) =>
        processId > 0 && GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var serverId) && serverId == (uint)processId;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
}
