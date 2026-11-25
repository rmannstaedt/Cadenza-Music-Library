using Microsoft.Extensions.Options;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;

namespace Cadenza.Application.Services;

// Coordinates approved folder moves, durable journal transitions, and recovery from interrupted operations.
public sealed class AudioFolderTransformationExecutionService : IAudioFolderTransformationExecutionService
{
    private readonly IAudioFileLocationRepository locationRepository;
    private readonly IAudioFolderTransformationPlanningService planningService;
    private readonly IAudioFolderTransformationInspector inspector;
    private readonly IAudioFolderMutationAdapter mutationAdapter;
    private readonly IAudioFolderOperationRepository operationRepository;
    private readonly IAudioLocationOperationAdmission operationAdmission;
    private readonly AudioStorageOptions? audioStorageOptions;
    private readonly IAudioStorageRootSynchronizer? rootSynchronizer;
    private readonly IAudioLocationSnapshotPublisher? snapshotPublisher;

    // Connects approved rename plans to the filesystem adapter, journal, and shared operation admission.
    public AudioFolderTransformationExecutionService(
        IAudioFileLocationRepository locationRepository,
        IAudioFolderTransformationPlanningService planningService,
        IAudioFolderTransformationInspector inspector,
        IAudioFolderMutationAdapter mutationAdapter,
        IAudioFolderOperationRepository operationRepository,
        IAudioLocationOperationAdmission operationAdmission,
        IOptions<AudioStorageOptions>? audioStorageOptions = null,
        IAudioStorageRootSynchronizer? rootSynchronizer = null,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null)
    {
        this.locationRepository = locationRepository;
        this.planningService = planningService;
        this.inspector = inspector;
        this.mutationAdapter = mutationAdapter;
        this.operationRepository = operationRepository;
        this.operationAdmission = operationAdmission;
        this.rootSynchronizer = rootSynchronizer;
        this.snapshotPublisher = snapshotPublisher;
        this.audioStorageOptions = audioStorageOptions?.Value;
    }

    // Holds location admission through execution, then refreshes the snapshot outside the write lease.
    public async Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds,
        CancellationToken cancellationToken = default)
    {
        AudioFolderTransformationExecutionResult operation;
        await using (await operationAdmission.AcquireAsync(cancellationToken))
        {
            operation = await ExecuteCoreAsync(plan, approvedEntryIds, cancellationToken);
        }

        var publication = snapshotPublisher is null ? null : await snapshotPublisher.PublishAsync(cancellationToken);
        return operation with { SnapshotWarning = publication?.WarningMessage };
    }

    // Journals approved entries, rechecks the preview, and verifies each move before reconciling its SQL paths.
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

            // Earlier entries can take time. Revisit the exact paths after journaling and before this move.
            var beforeMove = await InspectPathStateAsync(currentState, entry, cancellationToken);
            if (beforeMove.Evidence != PathEvidence.UnchangedSource)
            {
                var reason = beforeMove.Message ?? "The source is already absent and the target exists.";
                await FailEntryAndStopAsync(
                    operation.OperationId,
                    selectedEntries,
                    index,
                    $"Rename stopped before moving this folder. {reason}",
                    CancellationToken.None);
                return await LoadResultAsync(operation.OperationId, CancellationToken.None);
            }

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
                if (pathState.Evidence != PathEvidence.UnchangedSource)
                {
                    return await InterruptAsync(
                        operation.OperationId, selectedEntries, index,
                        pathState.Message ?? $"The rename may have completed before an error was reported: {exception.Message}",
                        CancellationToken.None);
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
            if (verifiedState.Evidence == PathEvidence.Ambiguous)
            {
                return await InterruptAsync(
                    operation.OperationId, selectedEntries, index,
                    verifiedState.Message ?? "The move could not be verified.",
                    cancellationToken);
            }

            if (verifiedState.Evidence == PathEvidence.UnchangedSource)
            {
                await FailEntryAndStopAsync(
                    operation.OperationId,
                    selectedEntries,
                    index,
                    verifiedState.Message ?? "Post-rename verification failed.",
                    cancellationToken);
                return await LoadResultAsync(operation.OperationId, cancellationToken);
            }

            try
            {
                await operationRepository.CompleteEntryAndReconcileAsync(
                    operation.OperationId, entry.EntryId, DateTime.UtcNow, recovered: false, cancellationToken);
            }
            catch (AudioFolderReconciliationConflictException exception)
            {
                return await InterruptAsync(
                    operation.OperationId, selectedEntries, index, exception.Message, cancellationToken);
            }
        }

        await operationRepository.SetOperationStateAsync(
            operation.OperationId,
            AudioFolderOperationState.Completed,
            DateTime.UtcNow,
            cancellationToken: cancellationToken);
        return await LoadResultAsync(operation.OperationId, cancellationToken);
    }

    // Verifies a completed operation's current targets before proposing a move back to its original names.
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
        foreach (var journalEntry in operation.Entries)
        {
            var reason = CheckJournalBinding(state, ToPlanEntry(journalEntry), out _, requireTargetObservation: true);
            if (reason is not null)
            {
                throw new InvalidOperationException(reason);
            }
        }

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
            if (!string.Equals(entry.TargetPath, journalEntry.SourcePath, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(entry.SourcePath, journalEntry.TargetPath, StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add("The reverse paths differ from the operation journal.");
            }

            if (entry.CatalogDiscId != journalEntry.CatalogDiscId
                || entry.ObservedDiscIndex != journalEntry.ObservedDiscIndex)
            {
                reasons.Add("The catalog identity changed after the original operation.");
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

    // Acquires recovery admission, examines unfinished entries, and publishes their recovered path state.
    public async Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
        CancellationToken cancellationToken = default)
    {
        IReadOnlyCollection<AudioFolderTransformationExecutionResult> operations;
        await using (await operationAdmission.AcquireAsync(
                         cancellationToken, waitForAvailability: true, allowIncompleteJournal: true))
        {
            operations = await RecoverIncompleteCoreAsync(cancellationToken);
        }

        if (operations.Count == 0 || snapshotPublisher is null)
        {
            return operations;
        }

        var publication = await snapshotPublisher.PublishAsync(cancellationToken);
        return operations.Select(operation => operation with { SnapshotWarning = publication.WarningMessage }).ToArray();
    }

    // Returns unresolved journal entries for the UI to report without performing recovery.
    public async Task<IReadOnlyCollection<AudioFolderRecoveryIssue>> ReadRecoveryIssuesAsync(
        CancellationToken cancellationToken = default)
    {
        var operations = await operationRepository.LoadIncompleteAsync(cancellationToken);
        return operations.SelectMany(operation => operation.Entries
            .Where(entry => entry.State is AudioFolderOperationEntryState.Started or AudioFolderOperationEntryState.Pending)
            .DefaultIfEmpty(operation.Entries.FirstOrDefault())
            .Where(entry => entry is not null)
            .Select(entry => new AudioFolderRecoveryIssue(
                operation.OperationId,
                entry!.SourcePath,
                entry.TargetPath,
                entry.Error ?? operation.Error ?? "The journal needs to be checked before another location operation can run.")))
            .ToArray();
    }

    // Restores verifiable root bindings, then compares both names and the recorded inventory to determine each outcome.
    private async Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteCoreAsync(
        CancellationToken cancellationToken)
    {
        var operations = await operationRepository.LoadIncompleteAsync(cancellationToken);
        if (operations.Count == 0)
        {
            return [];
        }

        if (rootSynchronizer is not null && audioStorageOptions is not null)
        {
            IReadOnlyCollection<AudioStorageRoot> configuredRoots;
            try
            {
                configuredRoots = AudioGenreStorageCatalog.CreateConfiguredRoots(audioStorageOptions);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                // A malformed requested profile cannot help restore a journaled binding.
                configuredRoots = [];
            }

            await rootSynchronizer.RestoreJournalBindingsAsync(configuredRoots, operations, cancellationToken);
        }

        var currentState = await locationRepository.LoadSnapshotAsync(cancellationToken);
        var results = new List<AudioFolderTransformationExecutionResult>();
        foreach (var operation in operations.OrderBy(candidate => candidate.CreatedAtUtc))
        {
            var hasFailure = false;
            string? recoveryIssue = null;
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

                var planEntry = ToPlanEntry(entry);
                var pathState = await InspectPathStateAsync(currentState, planEntry, cancellationToken);
                if (pathState.Evidence == PathEvidence.VerifiedTarget)
                {
                    try
                    {
                        await operationRepository.CompleteEntryAndReconcileAsync(
                            operation.OperationId, entry.EntryId, DateTime.UtcNow, recovered: true, cancellationToken);
                        continue;
                    }
                    catch (AudioFolderReconciliationConflictException exception)
                    {
                        pathState = new PathState(PathEvidence.Ambiguous, exception.Message);
                    }
                }

                if (pathState.Evidence == PathEvidence.UnchangedSource)
                {
                    hasFailure = true;
                    await operationRepository.SetEntryStateAsync(
                        operation.OperationId,
                        entry.EntryId,
                        AudioFolderOperationEntryState.Failed,
                        DateTime.UtcNow,
                        pathState.Message,
                        cancellationToken);
                    continue;
                }

                var message = pathState.Message ?? "Recovery could not verify the original folder binding.";
                recoveryIssue ??= message;
                await MarkStartedForRecoveryAsync(operation.OperationId, entry.EntryId, message, cancellationToken);
            }

            var recoveredState = recoveryIssue is not null
                ? AudioFolderOperationState.Interrupted
                : hasFailure ? AudioFolderOperationState.Failed : AudioFolderOperationState.Completed;
            await operationRepository.SetOperationStateAsync(operation.OperationId, recoveredState, DateTime.UtcNow,
                recoveryIssue ?? (hasFailure ? "Recovery stopped without starting or repeating any rename." : null),
                cancellationToken);
            results.Add(await LoadResultAsync(operation.OperationId, cancellationToken));
        }

        return results;
    }

    // Matches the approval to accepted preview entries and establishes the order recorded in the journal.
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

    // Revalidates every approved entry against current evidence before the first physical move.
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

    // Retains the in-progress entry as Started so later recovery can distinguish an uncertain move.
    private async Task<AudioFolderTransformationExecutionResult> InterruptAsync(
        Guid operationId,
        IReadOnlyList<AudioFolderTransformationPlanEntry> entries,
        int currentIndex,
        string reason,
        CancellationToken cancellationToken)
    {
        await MarkStartedForRecoveryAsync(operationId, entries[currentIndex].EntryId, reason, cancellationToken);
        await operationRepository.SetOperationStateAsync(
            operationId, AudioFolderOperationState.Interrupted, DateTime.UtcNow, reason, cancellationToken);
        await MarkRemainingNotStartedAsync(operationId, entries, currentIndex + 1, cancellationToken);
        return await LoadResultAsync(operationId, cancellationToken);
    }

    private Task MarkStartedForRecoveryAsync(
        Guid operationId,
        string entryId,
        string reason,
        CancellationToken cancellationToken) =>
        operationRepository.SetEntryStateAsync(
            operationId, entryId, AudioFolderOperationEntryState.Started, DateTime.UtcNow, reason, cancellationToken);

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

    // Classifies source and target observations under the journaled binding by comparing their inventories with the approved evidence.
    private async Task<PathState> InspectPathStateAsync(
        AudioLocationSnapshotState state,
        AudioFolderTransformationPlanEntry entry,
        CancellationToken cancellationToken)
    {
        var bindingError = CheckJournalBinding(state, entry, out var root);
        if (bindingError is not null)
        {
            return new PathState(PathEvidence.Ambiguous, bindingError);
        }

        var rootPath = root!.RootPath;
        var inspections = await inspector.InspectAsync(
            [
                new AudioFolderTransformationInspectionRequest(entry.RootKey, rootPath, entry.SourceRelativePath),
                new AudioFolderTransformationInspectionRequest(entry.RootKey, rootPath, entry.TargetRelativePath)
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
        foreach (var inspection in new[] { source, target })
        {
            if (!inspection.IsWithinRoot || inspection.ContainsReparsePoint || !string.IsNullOrWhiteSpace(inspection.FailureReason))
            {
                return new PathState(PathEvidence.Ambiguous,
                    inspection.FailureReason ?? "The journaled folder path could not be verified within its original root.");
            }
        }

        if (source.SourceExists && target.SourceExists)
        {
            return new PathState(PathEvidence.Ambiguous,
                "Both journaled folders exist. Restore the original source or verified target before retrying recovery.");
        }

        if (!source.SourceExists && !target.SourceExists)
        {
            return new PathState(PathEvidence.Ambiguous,
                "Both journaled folders are missing. Restore access to the original location and retry recovery.");
        }

        if (source.SourceExists)
        {
            var sourceMatches = string.Equals(
                AudioFolderInventoryFingerprint.Create(source.Inventory),
                entry.InventoryFingerprint,
                StringComparison.Ordinal);
            return sourceMatches
                ? new PathState(PathEvidence.UnchangedSource, "The source remains unchanged. The rename did not complete.")
                : new PathState(PathEvidence.Ambiguous, "The source inventory no longer matches the approved preview.");
        }

        var fingerprint = AudioFolderInventoryFingerprint.Create(target.Inventory);
        return string.Equals(fingerprint, entry.InventoryFingerprint, StringComparison.Ordinal)
            ? new PathState(PathEvidence.VerifiedTarget, null)
            : new PathState(PathEvidence.Ambiguous, "The target inventory does not match the approved preview.");
    }

    // Checks that current SQL still resolves the journaled source and target under the same root.
    private string? CheckJournalBinding(
        AudioLocationSnapshotState state,
        AudioFolderTransformationPlanEntry entry,
        out AudioStorageRoot? root,
        bool requireTargetObservation = false)
    {
        root = state.Roots.SingleOrDefault(candidate => string.Equals(
            candidate.Key, entry.RootKey, StringComparison.OrdinalIgnoreCase));
        if (root is null
            || !AudioStorageRootBinding.MatchesJournaledPath(root.RootPath, entry.SourceRelativePath, entry.SourcePath)
            || !AudioStorageRootBinding.MatchesJournaledPath(root.RootPath, entry.TargetRelativePath, entry.TargetPath))
        {
            return $"Restore the original storage root for '{entry.SourcePath}' before retrying.";
        }

        var observations = state.DiscLocations.Where(location =>
            string.Equals(location.RootKey, entry.RootKey, StringComparison.OrdinalIgnoreCase)
            && (string.Equals(location.RelativeFolderPath, entry.TargetRelativePath, StringComparison.OrdinalIgnoreCase)
                || (!requireTargetObservation && string.Equals(
                    location.RelativeFolderPath, entry.SourceRelativePath, StringComparison.OrdinalIgnoreCase))))
            .Take(2)
            .ToArray();
        if (observations.Length != 1
            || observations[0].CatalogDiscId != entry.CatalogDiscId
            || observations[0].ObservedDiscIndex != entry.ObservedDiscIndex)
        {
            return "The SQL location no longer identifies exactly one journaled folder. Review the retained observations before retrying.";
        }

        return null;
    }

    private static AudioFolderTransformationPlanEntry ToPlanEntry(AudioFolderOperationJournalEntry entry) =>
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

    // Builds the reported outcome from durable journal state after persistence.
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
        var counts = $"{completed} completed, {failed} failed, {notStarted} not started";
        return operation.State == AudioFolderOperationState.Interrupted && !string.IsNullOrWhiteSpace(operation.Error)
            ? $"Operation {operation.OperationId} requires recovery. {operation.Error}"
            : $"Operation {operation.OperationId}: {operation.State.ToString().ToLowerInvariant()}; {counts}";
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

    // Distinguishes inspectable evidence of a failed move from evidence that needs recovery.
    private enum PathEvidence
    {
        Ambiguous,
        UnchangedSource,
        VerifiedTarget
    }

    // Captures the verification result and the reason shown if the target is still unverified.
    private sealed record PathState(PathEvidence Evidence, string? Message);
}
