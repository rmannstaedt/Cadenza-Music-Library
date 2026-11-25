using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

// Runs the startup worker's batch of committed root scans and reports compact progress and results.
public sealed class AudioLocationStartupScanService(
    IAudioStorageRootReader rootReader,
    IAudioLocationRootScanner scanner,
    IAudioLocationScanBatchGate batchGate,
    AudioDiscGenreSynchronizer? genreSynchronizer = null)
{
    // Reads the effective roots, scans them in order, then verifies cross-root genre changes using completed observations.
    public async Task<AudioLocationStartupScanState> RunAsync(
        Func<AudioLocationStartupScanState, CancellationToken, Task> publishProgress,
        CancellationToken cancellationToken = default)
    {
        var current = AudioLocationStartupScanState.Running(0);
        try
        {
            var roots = await rootReader.LoadEnabledRootsAsync(cancellationToken);
            current = AudioLocationStartupScanState.Running(roots.Count) with
            {
                CurrentRootKey = roots.FirstOrDefault()?.Key
            };
            await publishProgress(current, cancellationToken);

            var results = new List<AudioLocationStartupRootSummary>();
            var genreScans = new List<AudioLocationScanResult>();
            var failures = new List<AudioLocationStartupScanFailure>();
            var genreOutcome = await batchGate.RunAsync(async token =>
            {
                for (var index = 0; index < roots.Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var root = roots[index];
                    try
                    {
                        var result = await scanner.ScanAsync(
                            root, new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Root, []),
                            token, waitForAvailability: true);
                        results.Add(AudioLocationStartupRootSummary.FromResult(result));
                        if (genreSynchronizer is not null)
                        {
                            genreScans.Add(result);
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        failures.Add(new AudioLocationStartupScanFailure(root.Key, exception.Message));
                    }

                    current = current with
                    {
                        CompletedRootCount = index + 1,
                        CurrentRootKey = index + 1 < roots.Count ? roots[index + 1].Key : null,
                        Results = results.ToArray(),
                        Failures = failures.ToArray()
                    };
                    await publishProgress(current, token);
                }

                return failures.Count == 0 && genreSynchronizer is not null
                    ? await genreSynchronizer.SynchronizeAsync(genreScans, selectedDiscs: null, token)
                    : AudioDiscGenreApplyResult.NoChanges;
            }, cancellationToken);

            var hasIssues = failures.Count > 0
                || results.Any(result => !result.RootEnumerationSucceeded || result.Issues.Count > 0)
                || genreOutcome.RepairDiscCount > 0 || genreOutcome.WarningMessage is not null;
            return current with
            {
                Phase = hasIssues ? AudioLocationStartupScanPhase.CompletedWithIssues : AudioLocationStartupScanPhase.Completed,
                CurrentRootKey = null,
                UpdatedGenreDiscCount = genreOutcome.UpdatedDiscCount,
                RepairGenreDiscCount = genreOutcome.RepairDiscCount,
                GenreOutcomeWarning = genreOutcome.WarningMessage
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return current with { Phase = AudioLocationStartupScanPhase.Cancelled, CurrentRootKey = null };
        }
        catch (Exception exception)
        {
            return current with
            {
                Phase = AudioLocationStartupScanPhase.Failed,
                CurrentRootKey = null,
                FailureMessage = exception.Message
            };
        }
    }
}
