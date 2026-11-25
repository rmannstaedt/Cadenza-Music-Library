using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using Cadenza.Application.Filesystem;

namespace Cadenza;

// Identifies the progress frames exchanged across the startup scan pipe.
internal enum StartupScanFrameKind
{
    Started = 1,
    RootCompleted,
    Issues,
    Terminal
}

// Carries one root's completion counts and failure information without including its inventory rows.
internal sealed record StartupScanRootFrame(
    string Key,
    bool EnumerationSucceeded,
    int DiscLocationCount,
    int AudioFileCount,
    int IssueCount,
    string? FailureMessage = null);

// Carries typed scan progress or terminal state over the private channel.
internal sealed record StartupScanProgressFrame(
    int Version,
    StartupScanFrameKind Kind,
    int TotalRoots,
    int CompletedRoots,
    string? NextRootKey = null,
    StartupScanRootFrame? Root = null,
    string? IssueRootKey = null,
    AudioLocationScanIssue[]? Issues = null,
    AudioLocationStartupScanPhase? TerminalPhase = null,
    string? FailureMessage = null,
    int UpdatedGenreDiscCount = 0,
    int RepairGenreDiscCount = 0,
    string? GenreOutcomeWarning = null);

// Carries the admitted catalog connection and profile identity over the verified worker channel.
internal sealed record StartupScanWorkerGrant(
    int Version,
    int ParentProcessId,
    string ConnectionString,
    string CoordinationDirectory,
    Guid WriterProfileId)
{
    // Limits diagnostic string output to the grant type so it cannot disclose connection details.
    public override string ToString() => nameof(StartupScanWorkerGrant);
}

// Defines bounded scan framing and reconstructs the parent scan state from ordered worker messages.
internal static class StartupAudioScanWorkerProtocol
{
    public const string Argument = "--startup-audio-scan-worker";
    public const string PipeEnvironmentVariable = "CADENZA_STARTUP_SCAN_PIPE";
    public const int Version = 2;
    public const int MaximumFrameBytes = 1024 * 1024;
    private const int MaximumIssuesPerFrame = 24;
    private static readonly TimeSpan TerminalCloseTimeout = TimeSpan.FromSeconds(5);

    // Recognizes the private worker invocation so it bypasses interactive startup.
    public static bool IsWorkerProcess(IEnumerable<string>? arguments = null) =>
        (arguments ?? Environment.GetCommandLineArgs()).Contains(Argument, StringComparer.OrdinalIgnoreCase);

    // Frames the initial root count and next root before the worker begins scanning.
    public static StartupScanProgressFrame Started(AudioLocationStartupScanState state) =>
        new(Version, StartupScanFrameKind.Started, state.TotalRootCount, 0, state.CurrentRootKey);

    // Carries the final phase and result counts the parent uses to verify completion.
    public static StartupScanProgressFrame Terminal(AudioLocationStartupScanState state) =>
        new(Version, StartupScanFrameKind.Terminal, state.TotalRootCount, state.CompletedRootCount,
            TerminalPhase: state.Phase, FailureMessage: state.FailureMessage,
            UpdatedGenreDiscCount: state.UpdatedGenreDiscCount,
            RepairGenreDiscCount: state.RepairGenreDiscCount, GenreOutcomeWarning: state.GenreOutcomeWarning);

    // Sends a root summary and any issue chunks before the parent publishes that root as complete.
    public static async Task WriteCompletedRootAsync(
        Stream stream,
        AudioLocationStartupScanState state,
        bool reconciled,
        CancellationToken cancellationToken)
    {
        var result = reconciled ? state.Results.Last() : null;
        var failure = reconciled ? null : state.Failures.Last();
        var root = result is not null
            ? new StartupScanRootFrame(result.RootKey, result.RootEnumerationSucceeded,
                result.DiscLocationCount, result.AudioFileCount, result.Issues.Count)
            : new StartupScanRootFrame(failure!.RootKey, false, 0, 0, 0, failure.Message);
        await WriteFrameAsync(stream, new StartupScanProgressFrame(
            Version, StartupScanFrameKind.RootCompleted, state.TotalRootCount, state.CompletedRootCount,
            state.CurrentRootKey, root), cancellationToken);

        if (result is null)
        {
            return;
        }

        foreach (var issues in result.Issues.Chunk(MaximumIssuesPerFrame))
        {
            await WriteIssuesAsync(stream, state, result.RootKey, issues, cancellationToken);
        }
    }

    // Subdivides issue chunks by serialized byte size before writing them to the bounded channel.
    private static async Task WriteIssuesAsync(
        Stream stream,
        AudioLocationStartupScanState state,
        string rootKey,
        AudioLocationScanIssue[] issues,
        CancellationToken cancellationToken)
    {
        var packet = new StartupScanProgressFrame(
            Version, StartupScanFrameKind.Issues, state.TotalRootCount, state.CompletedRootCount,
            IssueRootKey: rootKey, Issues: issues);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(packet);
        if (bytes.Length <= MaximumFrameBytes || issues.Length == 1)
        {
            await WriteBytesAsync(stream, bytes, cancellationToken);
            return;
        }

        var midpoint = issues.Length / 2;
        await WriteIssuesAsync(stream, state, rootKey, issues[..midpoint], cancellationToken);
        await WriteIssuesAsync(stream, state, rootKey, issues[midpoint..], cancellationToken);
    }

    // Reassembles validated progress and accepts a terminal result only after the required frames arrive.
    public static async Task<AudioLocationStartupScanState> ReadProgressAsync(
        Stream stream,
        Action<AudioLocationStartupScanState> publishProgress,
        CancellationToken cancellationToken)
    {
        var state = AudioLocationStartupScanState.Running(0);
        var rootsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var started = false;
        while (await ReadFrameAsync<StartupScanProgressFrame>(stream, cancellationToken) is { } frame)
        {
            if (frame.Version != Version)
            {
                throw new InvalidDataException("The startup scan reported an incompatible protocol version.");
            }

            switch (frame.Kind)
            {
                case StartupScanFrameKind.Started when !started
                    && frame.TotalRoots >= 0 && frame.CompletedRoots == 0
                    && (frame.TotalRoots == 0 ? frame.NextRootKey is null : !string.IsNullOrWhiteSpace(frame.NextRootKey)):
                    started = true;
                    state = AudioLocationStartupScanState.Running(frame.TotalRoots) with { CurrentRootKey = frame.NextRootKey };
                    publishProgress(state);
                    break;

                case StartupScanFrameKind.RootCompleted when started
                    && frame.TotalRoots == state.TotalRootCount && frame.CompletedRoots == state.CompletedRootCount + 1
                    && frame.CompletedRoots <= frame.TotalRoots && frame.Root is { } root
                    && root.Key == state.CurrentRootKey && rootsSeen.Add(root.Key)
                    && root.IssueCount >= 0 && root.DiscLocationCount >= 0 && root.AudioFileCount >= 0
                    && (frame.CompletedRoots == frame.TotalRoots ? frame.NextRootKey is null
                        : !string.IsNullOrWhiteSpace(frame.NextRootKey) && !rootsSeen.Contains(frame.NextRootKey)):
                    state = await ReadCompletedRootAsync(stream, state, frame, root, cancellationToken);
                    publishProgress(state);
                    break;

                case StartupScanFrameKind.Terminal:
                    var terminal = ValidateTerminal(state, frame, started);
                    using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        deadline.CancelAfter(TerminalCloseTimeout);
                        try
                        {
                            if (await ReadFrameAsync<StartupScanProgressFrame>(stream, deadline.Token) is not null)
                            {
                                throw new InvalidDataException("The startup scan sent data after its terminal message.");
                            }
                        }
                        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                        {
                            throw new InvalidDataException("The startup scan did not close its private channel after completion.");
                        }
                    }

                    return terminal;

                default:
                    throw new InvalidDataException("The startup scan sent an out-of-order or invalid progress message.");
            }
        }

        throw new InvalidDataException("The startup scan closed its channel without reporting completion.");
    }

    private static async Task<AudioLocationStartupScanState> ReadCompletedRootAsync(
        Stream stream,
        AudioLocationStartupScanState state,
        StartupScanProgressFrame frame,
        StartupScanRootFrame root,
        CancellationToken cancellationToken)
    {
        state = state with { CompletedRootCount = frame.CompletedRoots, CurrentRootKey = frame.NextRootKey };
        if (root.FailureMessage is not null)
        {
            if (string.IsNullOrWhiteSpace(root.FailureMessage) || root.IssueCount != 0
                || root.DiscLocationCount != 0 || root.AudioFileCount != 0 || root.EnumerationSucceeded)
            {
                throw new InvalidDataException("The startup scan sent an invalid root failure.");
            }

            return state with { Failures = [.. state.Failures, new(root.Key, root.FailureMessage)] };
        }

        var issues = new List<AudioLocationScanIssue>();
        while (issues.Count < root.IssueCount)
        {
            var packet = await ReadFrameAsync<StartupScanProgressFrame>(stream, cancellationToken);
            if (packet is not { Version: Version, Kind: StartupScanFrameKind.Issues, Issues: { Length: > 0 } batch }
                || batch.Length > MaximumIssuesPerFrame || packet.IssueRootKey != root.Key
                || packet.TotalRoots != state.TotalRootCount || packet.CompletedRoots != state.CompletedRootCount
                || batch.Length > root.IssueCount - issues.Count
                || batch.Any(issue => issue is null || string.IsNullOrWhiteSpace(issue.Code)
                    || issue.Path is null || issue.Message is null || !Enum.IsDefined(issue.Status)))
            {
                throw new InvalidDataException("The startup scan sent incomplete or invalid root issues.");
            }

            issues.AddRange(batch);
        }

        var summary = new AudioLocationStartupRootSummary(
            root.Key, root.EnumerationSucceeded, root.DiscLocationCount, root.AudioFileCount, issues.ToArray());
        return state with { Results = [.. state.Results, summary] };
    }

    private static AudioLocationStartupScanState ValidateTerminal(
        AudioLocationStartupScanState state, StartupScanProgressFrame frame, bool started)
    {
        var phase = frame.TerminalPhase;
        var successful = phase is AudioLocationStartupScanPhase.Completed or AudioLocationStartupScanPhase.CompletedWithIssues;
        var hasIssues = state.Failures.Count > 0 || state.Results.Any(result =>
            !result.RootEnumerationSucceeded || result.Issues.Count > 0)
            || frame.RepairGenreDiscCount > 0 || frame.GenreOutcomeWarning is not null;
        var hasGenreOutcome = frame.UpdatedGenreDiscCount > 0 || frame.RepairGenreDiscCount > 0
            || frame.GenreOutcomeWarning is not null;
        if (frame.CompletedRoots != state.CompletedRootCount || frame.TotalRoots != state.TotalRootCount
            || (!successful && phase is not (AudioLocationStartupScanPhase.Failed or AudioLocationStartupScanPhase.Cancelled))
            || (successful && (!started || frame.CompletedRoots != frame.TotalRoots
                || (phase == AudioLocationStartupScanPhase.CompletedWithIssues) != hasIssues))
            || (phase == AudioLocationStartupScanPhase.Failed && string.IsNullOrWhiteSpace(frame.FailureMessage))
            || frame.UpdatedGenreDiscCount < 0 || frame.RepairGenreDiscCount < 0
            || frame.GenreOutcomeWarning is { Length: 0 or > 512 }
            || (hasGenreOutcome && (!successful || state.TotalRootCount == 0
                || state.Failures.Count > 0 || state.Results.Any(result => !result.RootEnumerationSucceeded))))
        {
            throw new InvalidDataException("The startup scan sent an invalid terminal message.");
        }

        return state with
        {
            Phase = phase!.Value,
            FailureMessage = frame.FailureMessage,
            CurrentRootKey = null,
            UpdatedGenreDiscCount = frame.UpdatedGenreDiscCount,
            RepairGenreDiscCount = frame.RepairGenreDiscCount,
            GenreOutcomeWarning = frame.GenreOutcomeWarning
        };
    }

    // Serializes a message into a length-prefixed payload for the private scan stream.
    public static Task WriteFrameAsync<T>(Stream stream, T message, CancellationToken cancellationToken) =>
        WriteBytesAsync(stream, JsonSerializer.SerializeToUtf8Bytes(message), cancellationToken);

    private static async Task WriteBytesAsync(Stream stream, byte[] bytes, CancellationToken cancellationToken)
    {
        if (bytes.Length is <= 0 or > MaximumFrameBytes)
        {
            throw new InvalidDataException("A startup scan message exceeds the channel limit.");
        }

        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await stream.WriteAsync(header, cancellationToken);
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    // Reads one bounded frame and distinguishes clean closure from invalid or incomplete payloads.
    public static async Task<T?> ReadFrameAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
    {
        var header = new byte[sizeof(int)];
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        if (read == 0)
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (read != header.Length || length is <= 0 or > MaximumFrameBytes)
        {
            throw new InvalidDataException("The startup scan message header is invalid.");
        }

        var bytes = new byte[length];
        try
        {
            await stream.ReadExactlyAsync(bytes, cancellationToken);
            return JsonSerializer.Deserialize<T>(bytes)
                ?? throw new InvalidDataException("The startup scan sent an empty message.");
        }
        catch (Exception exception) when (exception is JsonException or EndOfStreamException)
        {
            throw new InvalidDataException("The startup scan sent a malformed or truncated message.");
        }
    }
}
