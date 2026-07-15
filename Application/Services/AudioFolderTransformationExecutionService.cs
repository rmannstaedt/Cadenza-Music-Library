using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class AudioFolderTransformationExecutionService : IAudioFolderTransformationExecutionService
{
    private readonly IAudioFileLocationRepository locationRepository;
    private readonly IAudioFolderTransformationPlanningService planningService;
    private readonly IAudioFolderTransformationInspector inspector;
    private readonly IAudioFolderMutationAdapter mutationAdapter;
    private readonly IAudioFolderOperationRepository operationRepository;
    private readonly SemaphoreSlim executionGate = new(1, 1);

    public AudioFolderTransformationExecutionService(
        IAudioFileLocationRepository locationRepository,
        IAudioFolderTransformationPlanningService planningService,
        IAudioFolderTransformationInspector inspector,
        IAudioFolderMutationAdapter mutationAdapter,
        IAudioFolderOperationRepository operationRepository)
    {
        this.locationRepository = locationRepository;
        this.planningService = planningService;
        this.inspector = inspector;
        this.mutationAdapter = mutationAdapter;
        this.operationRepository = operationRepository;
    }

    public async Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds,
        CancellationToken cancellationToken = default)
    {
        await executionGate.WaitAsync(cancellationToken);
        try
        {
            var incompleteOperations = await operationRepository.LoadIncompleteAsync(cancellationToken);
            if (incompleteOperations.Count > 0)
            {
                throw new InvalidOperationException(
                    "An incomplete folder operation must be recovered before another rename can start. Restart Music Library to run journal recovery.");
            }

            return await ExecuteCoreAsync(plan, approvedEntryIds, cancellationToken);
        }
        finally
        {
            executionGate.Release();
        }
    }

    private async Task<AudioFolderTransformationExecutionResult> ExecuteCoreAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds,
        CancellationToken cancellationToken)
    {
        var selectedEntries = ResolveApprovedEntries(plan, approvedEntryIds);
        var operation = CreateOperation(plan, selectedEntries);
        await operationRepository.CreateAsync(operation, cancellationToken);

        var currentState = await locationRepository.LoadSnapshotAsync(cancellationToken);
        var currentPlan = await planningService.CreatePlanAsync(
            currentState,
            selectedEntries
                .Select(entry => new AudioFolderTransformationSelection(entry.RootKey, entry.SourceRelativePath))
                .ToArray(),
            plan.Target,
            cancellationToken);
        var preflightErrors = ValidatePreflight(selectedEntries, currentPlan.Entries);
        if (preflightErrors.Count > 0)
        {
            await FailPreflightAsync(operation.OperationId, selectedEntries, preflightErrors, cancellationToken);
            return await LoadResultAsync(operation.OperationId, cancellationToken);
        }

        var startedAtUtc = DateTime.UtcNow;
        await operationRepository.SetOperationStateAsync(
            operation.OperationId,
            AudioFolderOperationState.Running,
            startedAtUtc,
            cancellationToken: cancellationToken);

        for (var index = 0; index < selectedEntries.Count; index++)
        {
            var entry = selectedEntries[index];
            var entryStartedAtUtc = DateTime.UtcNow;
            await operationRepository.SetEntryStateAsync(
                operation.OperationId,
                entry.EntryId,
                AudioFolderOperationEntryState.Started,
                entryStartedAtUtc,
                cancellationToken: cancellationToken);

            try
            {
                await mutationAdapter.RenameAsync(entry.SourcePath, entry.TargetPath, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                await operationRepository.SetOperationStateAsync(
                    operation.OperationId,
                    AudioFolderOperationState.Interrupted,
                    DateTime.UtcNow,
                    "Execution was cancelled; recovery will inspect the started entry without repeating it.",
                    CancellationToken.None);
                throw;
            }
            catch (Exception exception)
            {
                var pathState = await InspectPathStateAsync(currentState, entry, CancellationToken.None);
                if (pathState.IsVerifiedTarget)
                {
                    await operationRepository.SetEntryStateAsync(
                        operation.OperationId,
                        entry.EntryId,
                        AudioFolderOperationEntryState.Started,
                        DateTime.UtcNow,
                        $"The rename may have completed before an error was reported: {exception.Message}",
                        CancellationToken.None);
                    await operationRepository.SetOperationStateAsync(
                        operation.OperationId,
                        AudioFolderOperationState.Interrupted,
                        DateTime.UtcNow,
                        "A started entry requires journal recovery before another operation may run.",
                        CancellationToken.None);
                    await MarkRemainingNotStartedAsync(operation.OperationId, selectedEntries, index + 1, CancellationToken.None);
                    return await LoadResultAsync(operation.OperationId, CancellationToken.None);
                }

                await FailEntryAndStopAsync(
                    operation.OperationId,
                    selectedEntries,
                    index,
                    pathState.Message ?? exception.Message,
                    CancellationToken.None);
                return await LoadResultAsync(operation.OperationId, CancellationToken.None);
            }

            var verifiedState = await InspectPathStateAsync(currentState, entry, cancellationToken);
            if (!verifiedState.IsVerifiedTarget)
            {
                await FailEntryAndStopAsync(
                    operation.OperationId,
                    selectedEntries,
                    index,
                    verifiedState.Message ?? "Post-rename verification failed.",
                    cancellationToken);
                return await LoadResultAsync(operation.OperationId, cancellationToken);
            }

            await operationRepository.CompleteEntryAndReconcileAsync(
                operation.OperationId,
                entry.EntryId,
                DateTime.UtcNow,
                recovered: false,
                cancellationToken);
        }

        await operationRepository.SetOperationStateAsync(
            operation.OperationId,
            AudioFolderOperationState.Completed,
            DateTime.UtcNow,
            cancellationToken: cancellationToken);
        return await LoadResultAsync(operation.OperationId, cancellationToken);
    }

    public async Task<AudioFolderTransformationPlan> CreateReversePlanAsync(
        Guid operationId,
        CancellationToken cancellationToken = default)
    {
        var operation = await operationRepository.LoadAsync(operationId, cancellationToken)
            ?? throw new InvalidOperationException($"Folder operation '{operationId}' was not found.");
        if (operation.State != AudioFolderOperationState.Completed
            || operation.Entries.Any(entry => entry.State != AudioFolderOperationEntryState.Completed))
        {
            throw new InvalidOperationException("Only a fully verified completed operation can be reversed.");
        }

        var target = operation.Target == AudioFolderTransformationTarget.TrailingHash
            ? AudioFolderTransformationTarget.Leading
            : AudioFolderTransformationTarget.TrailingHash;
        var state = await locationRepository.LoadSnapshotAsync(cancellationToken);
        var plan = await planningService.CreatePlanAsync(
            state,
            operation.Entries
                .OrderBy(entry => entry.Sequence)
                .Select(entry => new AudioFolderTransformationSelection(entry.RootKey, entry.TargetRelativePath))
                .ToArray(),
            target,
            cancellationToken);
        var journalByCurrentPath = operation.Entries.ToDictionary(
            entry => SelectionKey(entry.RootKey, entry.TargetRelativePath),
            StringComparer.OrdinalIgnoreCase);
        var entries = plan.Entries.Select(entry =>
        {
            if (!journalByCurrentPath.TryGetValue(
                    SelectionKey(entry.RootKey, entry.SourceRelativePath),
                    out var journalEntry))
            {
                return Reject(entry, "The reverse candidate is not part of the verified operation journal.");
            }

            var reasons = new List<string>();
            if (!string.Equals(entry.TargetRelativePath, journalEntry.SourceRelativePath, StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add("The reverse target differs from the operation journal's original source.");
            }

            if (!string.Equals(entry.InventoryFingerprint, journalEntry.InventoryFingerprint, StringComparison.Ordinal))
            {
                reasons.Add("The folder inventory changed after the original operation.");
            }

            return reasons.Aggregate(entry, Reject);
        }).ToArray();
        return plan with
        {
            ReverseOfOperationId = operation.OperationId,
            Entries = entries
        };
    }

    public async Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
        CancellationToken cancellationToken = default)
    {
        await executionGate.WaitAsync(cancellationToken);
        try
        {
            return await RecoverIncompleteCoreAsync(cancellationToken);
        }
        finally
        {
            executionGate.Release();
        }
    }

    private async Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteCoreAsync(
        CancellationToken cancellationToken)
    {
        var operations = await operationRepository.LoadIncompleteAsync(cancellationToken);
        if (operations.Count == 0)
        {
            return [];
        }

        var currentState = await locationRepository.LoadSnapshotAsync(cancellationToken);
        var results = new List<AudioFolderTransformationExecutionResult>();
        foreach (var operation in operations.OrderBy(candidate => candidate.CreatedAtUtc))
        {
            var hasFailure = false;
            foreach (var entry in operation.Entries.OrderBy(candidate => candidate.Sequence))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.State == AudioFolderOperationEntryState.Completed)
                {
                    continue;
                }

                if (entry.State == AudioFolderOperationEntryState.Pending)
                {
                    hasFailure = true;
                    await operationRepository.SetEntryStateAsync(
                        operation.OperationId,
                        entry.EntryId,
                        AudioFolderOperationEntryState.NotStarted,
                        DateTime.UtcNow,
                        "Recovery never starts an entry that was not already journaled as started.",
                        cancellationToken);
                    continue;
                }

                if (entry.State is AudioFolderOperationEntryState.Failed
                    or AudioFolderOperationEntryState.NotStarted)
                {
                    hasFailure = true;
                    continue;
                }

                var planEntry = ToPlanEntry(operation, entry);
                var pathState = await InspectPathStateAsync(currentState, planEntry, cancellationToken);
                if (pathState.IsVerifiedTarget)
                {
                    await operationRepository.CompleteEntryAndReconcileAsync(
                        operation.OperationId,
                        entry.EntryId,
                        DateTime.UtcNow,
                        recovered: true,
                        cancellationToken);
                }
                else
                {
                    hasFailure = true;
                    await operationRepository.SetEntryStateAsync(
                        operation.OperationId,
                        entry.EntryId,
                        AudioFolderOperationEntryState.Failed,
                        DateTime.UtcNow,
                        pathState.Message ?? "Recovery could not verify the target state.",
                        cancellationToken);
                }
            }

            await operationRepository.SetOperationStateAsync(
                operation.OperationId,
                hasFailure ? AudioFolderOperationState.Failed : AudioFolderOperationState.Completed,
                DateTime.UtcNow,
                hasFailure ? "Recovery stopped without starting or repeating any rename." : null,
                cancellationToken);
            results.Add(await LoadResultAsync(operation.OperationId, cancellationToken));
        }

        return results;
    }

    private static IReadOnlyList<AudioFolderTransformationPlanEntry> ResolveApprovedEntries(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds)
    {
        if (approvedEntryIds.Count == 0)
        {
            throw new InvalidOperationException("Select at least one accepted preview entry.");
        }

        var distinctIds = approvedEntryIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (distinctIds.Length != approvedEntryIds.Count)
        {
            throw new InvalidOperationException("Approved preview entry IDs must be unique.");
        }

        var entriesById = plan.Entries.ToDictionary(entry => entry.EntryId, StringComparer.OrdinalIgnoreCase);
        var selected = new List<AudioFolderTransformationPlanEntry>();
        foreach (var entryId in distinctIds)
        {
            if (!entriesById.TryGetValue(entryId, out var entry))
            {
                throw new InvalidOperationException($"Preview entry '{entryId}' is not part of this plan.");
            }

            if (!entry.IsAccepted)
            {
                throw new InvalidOperationException($"Preview entry '{entryId}' was rejected and cannot be executed.");
            }

            selected.Add(entry);
        }

        return selected
            .OrderByDescending(entry => entry.SourcePath.Length)
            .ThenBy(entry => entry.SourcePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static AudioFolderOperationJournal CreateOperation(
        AudioFolderTransformationPlan plan,
        IReadOnlyList<AudioFolderTransformationPlanEntry> entries)
    {
        var targetNamingFormat = plan.Target == AudioFolderTransformationTarget.TrailingHash
            ? AudioFolderNamingFormat.TrailingHash
            : AudioFolderNamingFormat.Leading;
        var journalEntries = entries.Select((entry, index) => new AudioFolderOperationJournalEntry(
            entry.EntryId,
            index,
            entry.RootKey,
            entry.CatalogDiscId,
            entry.ObservedDiscIndex,
            entry.SourceRelativePath,
            entry.TargetRelativePath,
            entry.SourcePath,
            entry.TargetPath,
            targetNamingFormat,
            entry.InventoryFingerprint,
            entry.PhysicalFilePaths.ToArray(),
            AudioFolderOperationEntryState.Pending)).ToArray();
        return new AudioFolderOperationJournal(
            Guid.NewGuid(),
            plan.PlanId,
            plan.ReverseOfOperationId,
            plan.Target,
            AudioFolderOperationState.Prepared,
            DateTime.UtcNow,
            null,
            null,
            null,
            journalEntries);
    }

    private static IReadOnlyDictionary<string, string> ValidatePreflight(
        IReadOnlyList<AudioFolderTransformationPlanEntry> approvedEntries,
        IReadOnlyCollection<AudioFolderTransformationPlanEntry> currentEntries)
    {
        var currentById = currentEntries.ToDictionary(entry => entry.EntryId, StringComparer.OrdinalIgnoreCase);
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var approved in approvedEntries)
        {
            if (!currentById.TryGetValue(approved.EntryId, out var current))
            {
                errors[approved.EntryId] = "The selected folder no longer produces the approved preview entry.";
                continue;
            }

            var mismatch = CompareEvidence(approved, current);
            if (mismatch is not null)
            {
                errors[approved.EntryId] = mismatch;
            }
        }

        foreach (var duplicateTarget in approvedEntries.GroupBy(
                     entry => SelectionKey(entry.RootKey, entry.TargetRelativePath),
                     StringComparer.OrdinalIgnoreCase)
                 .Where(group => group.Count() > 1))
        {
            foreach (var entry in duplicateTarget)
            {
                errors[entry.EntryId] = "Two approved entries resolve to the same target folder.";
            }
        }

        return errors;
    }

    private static string? CompareEvidence(
        AudioFolderTransformationPlanEntry approved,
        AudioFolderTransformationPlanEntry current)
    {
        if (!current.IsAccepted)
        {
            return current.RejectionReason;
        }

        if (!string.Equals(approved.SourcePath, current.SourcePath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(approved.TargetPath, current.TargetPath, StringComparison.OrdinalIgnoreCase)
            || approved.CatalogDiscId != current.CatalogDiscId
            || approved.ObservedDiscIndex != current.ObservedDiscIndex)
        {
            return "The folder identity or approved source/target path changed after preview.";
        }

        if (!string.Equals(approved.InventoryFingerprint, current.InventoryFingerprint, StringComparison.Ordinal)
            || !approved.PhysicalFilePaths.SequenceEqual(current.PhysicalFilePaths, StringComparer.OrdinalIgnoreCase))
        {
            return "The folder inventory changed after preview.";
        }

        return null;
    }

    private async Task FailPreflightAsync(
        Guid operationId,
        IReadOnlyList<AudioFolderTransformationPlanEntry> entries,
        IReadOnlyDictionary<string, string> errors,
        CancellationToken cancellationToken)
    {
        foreach (var entry in entries)
        {
            await operationRepository.SetEntryStateAsync(
                operationId,
                entry.EntryId,
                errors.ContainsKey(entry.EntryId)
                    ? AudioFolderOperationEntryState.Failed
                    : AudioFolderOperationEntryState.NotStarted,
                DateTime.UtcNow,
                errors.TryGetValue(entry.EntryId, out var error)
                    ? error
                    : "The batch was not started because another approved entry failed preflight.",
                cancellationToken);
        }

        await operationRepository.SetOperationStateAsync(
            operationId,
            AudioFolderOperationState.Failed,
            DateTime.UtcNow,
            "The approved batch failed preflight; no folder was renamed.",
            cancellationToken);
    }

    private async Task FailEntryAndStopAsync(
        Guid operationId,
        IReadOnlyList<AudioFolderTransformationPlanEntry> entries,
        int failedIndex,
        string error,
        CancellationToken cancellationToken)
    {
        await operationRepository.SetEntryStateAsync(
            operationId,
            entries[failedIndex].EntryId,
            AudioFolderOperationEntryState.Failed,
            DateTime.UtcNow,
            error,
            cancellationToken);
        await MarkRemainingNotStartedAsync(operationId, entries, failedIndex + 1, cancellationToken);
        await operationRepository.SetOperationStateAsync(
            operationId,
            AudioFolderOperationState.Failed,
            DateTime.UtcNow,
            $"Execution stopped after entry {entries[failedIndex].EntryId} failed.",
            cancellationToken);
    }

    private async Task MarkRemainingNotStartedAsync(
        Guid operationId,
        IReadOnlyList<AudioFolderTransformationPlanEntry> entries,
        int firstIndex,
        CancellationToken cancellationToken)
    {
        for (var index = firstIndex; index < entries.Count; index++)
        {
            await operationRepository.SetEntryStateAsync(
                operationId,
                entries[index].EntryId,
                AudioFolderOperationEntryState.NotStarted,
                DateTime.UtcNow,
                "Not started because the fail-fast batch stopped at an earlier entry.",
                cancellationToken);
        }
    }

    private async Task<PathState> InspectPathStateAsync(
        AudioLocationSnapshotState state,
        AudioFolderTransformationPlanEntry entry,
        CancellationToken cancellationToken)
    {
        var root = state.Roots.SingleOrDefault(candidate => string.Equals(
            candidate.Key,
            entry.RootKey,
            StringComparison.OrdinalIgnoreCase));
        if (root is null)
        {
            return new PathState(false, "The journaled storage root is no longer configured.");
        }

        var inspections = await inspector.InspectAsync(
            [
                new AudioFolderTransformationInspectionRequest(entry.RootKey, root.RootPath, entry.SourceRelativePath),
                new AudioFolderTransformationInspectionRequest(entry.RootKey, root.RootPath, entry.TargetRelativePath)
            ],
            cancellationToken);
        var source = inspections.Single(candidate => string.Equals(
            candidate.SourceRelativePath,
            entry.SourceRelativePath,
            StringComparison.OrdinalIgnoreCase));
        var target = inspections.Single(candidate => string.Equals(
            candidate.SourceRelativePath,
            entry.TargetRelativePath,
            StringComparison.OrdinalIgnoreCase));
        if (source.SourceExists && target.SourceExists)
        {
            return new PathState(false, "Both the source and target folders exist; no automatic recovery is safe.");
        }

        if (!source.SourceExists && !target.SourceExists)
        {
            return new PathState(false, "Both the source and target folders are missing.");
        }

        if (source.SourceExists)
        {
            var sourceMatches = string.Equals(
                AudioFolderInventoryFingerprint.Create(source.Inventory),
                entry.InventoryFingerprint,
                StringComparison.Ordinal);
            return new PathState(
                false,
                sourceMatches
                    ? "The source remains unchanged; the rename did not complete."
                    : "The source remains but its inventory no longer matches the approved preview.");
        }

        if (!target.IsWithinRoot || target.ContainsReparsePoint || !string.IsNullOrWhiteSpace(target.FailureReason))
        {
            return new PathState(false, target.FailureReason ?? "The target is outside the root or contains a reparse point.");
        }

        var fingerprint = AudioFolderInventoryFingerprint.Create(target.Inventory);
        return string.Equals(fingerprint, entry.InventoryFingerprint, StringComparison.Ordinal)
            ? new PathState(true, null)
            : new PathState(false, "The target exists but its inventory does not match the approved preview.");
    }

    private static AudioFolderTransformationPlanEntry ToPlanEntry(
        AudioFolderOperationJournal operation,
        AudioFolderOperationJournalEntry entry) =>
        new(
            entry.EntryId,
            entry.RootKey,
            AudioStorageRootRole.Secondary,
            entry.SourceRelativePath,
            entry.TargetRelativePath,
            entry.SourcePath,
            entry.TargetPath,
            null,
            entry.CatalogDiscId,
            entry.ObservedDiscIndex,
            entry.PhysicalFilePaths,
            entry.InventoryFingerprint,
            0,
            0,
            0,
            0,
            [],
            []);

    private async Task<AudioFolderTransformationExecutionResult> LoadResultAsync(
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var operation = await operationRepository.LoadAsync(operationId, cancellationToken)
            ?? throw new InvalidOperationException($"Folder operation '{operationId}' was not found after persistence.");
        var entries = operation.Entries
            .OrderBy(entry => entry.Sequence)
            .Select(entry => new AudioFolderTransformationExecutionEntryResult(
                entry.EntryId,
                entry.State,
                entry.Error ?? EntryMessage(entry.State, entry.Recovered)))
            .ToArray();
        return new AudioFolderTransformationExecutionResult(
            operation.OperationId,
            operation.State,
            entries,
            OperationSummary(operation, entries));
    }

    private static string EntryMessage(AudioFolderOperationEntryState state, bool recovered) => state switch
    {
        AudioFolderOperationEntryState.Completed when recovered => "Completed and verified during journal recovery.",
        AudioFolderOperationEntryState.Completed => "Completed and verified.",
        AudioFolderOperationEntryState.Pending => "Pending.",
        AudioFolderOperationEntryState.Started => "Started; recovery inspection is required.",
        AudioFolderOperationEntryState.NotStarted => "Not started.",
        _ => "Failed."
    };

    private static string OperationSummary(
        AudioFolderOperationJournal operation,
        IReadOnlyCollection<AudioFolderTransformationExecutionEntryResult> entries)
    {
        var completed = entries.Count(entry => entry.State == AudioFolderOperationEntryState.Completed);
        var failed = entries.Count(entry => entry.State == AudioFolderOperationEntryState.Failed);
        var notStarted = entries.Count(entry => entry.State is AudioFolderOperationEntryState.Pending
            or AudioFolderOperationEntryState.NotStarted);
        return $"Operation {operation.OperationId}: {operation.State.ToString().ToLowerInvariant()}; "
            + $"{completed} completed, {failed} failed, {notStarted} not started";
    }

    private static AudioFolderTransformationPlanEntry Reject(
        AudioFolderTransformationPlanEntry entry,
        string reason) =>
        entry with
        {
            RejectionReasons = entry.RejectionReasons
                .Append(reason)
                .Distinct(StringComparer.Ordinal)
                .ToArray()
        };

    private static string SelectionKey(string rootKey, string relativePath) =>
        $"{rootKey}\0{relativePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)}";

    private sealed record PathState(bool IsVerifiedTarget, string? Message);
}
