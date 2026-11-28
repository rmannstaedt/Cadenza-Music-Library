using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

// Supplies current inspection evidence to the pure folder transformation planner.
public sealed class AudioFolderTransformationPlanningService : IAudioFolderTransformationPlanningService
{
    private readonly IAudioFolderTransformationInspector inspector;
    private readonly AudioFolderTransformationPlanner planner;

    public AudioFolderTransformationPlanningService(
        IAudioFolderTransformationInspector inspector,
        AudioFolderTransformationPlanner planner)
    {
        this.inspector = inspector;
        this.planner = planner;
    }

    // Deduplicates selected paths and inspects the ones with known roots before building a preview.
    public async Task<AudioFolderTransformationPlan> CreatePlanAsync(
        AudioLocationSnapshotState state,
        IReadOnlyCollection<AudioFolderTransformationSelection> selections,
        AudioFolderTransformationTarget target,
        CancellationToken cancellationToken = default)
    {
        var uniqueSelections = selections
            .DistinctBy(selection => SelectionKey(selection.RootKey, selection.SourceRelativePath),
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var roots = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var requests = uniqueSelections
            .Where(selection => roots.ContainsKey(selection.RootKey))
            .Select(selection => new AudioFolderTransformationInspectionRequest(
                selection.RootKey,
                roots[selection.RootKey].RootPath,
                selection.SourceRelativePath))
            .ToArray();
        var inspections = await inspector.InspectAsync(requests, cancellationToken);
        return planner.CreatePlan(
            state,
            uniqueSelections,
            inspections,
            target,
            Guid.NewGuid(),
            DateTime.UtcNow);
    }

    private static string SelectionKey(string rootKey, string relativePath) =>
        $"{rootKey}\0{relativePath}";
}
