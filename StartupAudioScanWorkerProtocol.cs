using System.Text.Json;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary;

internal static class StartupAudioScanWorkerProtocol
{
    public const string Argument = "--startup-audio-scan-worker";
    public const string StatePrefix = "MUSICLIBRARY_STARTUP_SCAN_STATE:";

    public static bool IsWorkerProcess(IEnumerable<string>? arguments = null)
    {
        arguments ??= Environment.GetCommandLineArgs();
        return arguments.Contains(Argument, StringComparer.OrdinalIgnoreCase);
    }

    public static string Serialize(AudioLocationStartupScanState state) =>
        StatePrefix + JsonSerializer.Serialize(state);

    public static bool TryDeserialize(
        string? line,
        out AudioLocationStartupScanState? state)
    {
        state = null;
        if (line is null || !line.StartsWith(StatePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        state = JsonSerializer.Deserialize<AudioLocationStartupScanState>(
            line.AsSpan(StatePrefix.Length));
        return state is not null;
    }
}
