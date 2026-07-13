using System.Collections.ObjectModel;
using System.IO;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class FolderTreeWorkspaceViewModel : ObservableObject
{
    private readonly AudioLocationPresentationService locations;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly IReadOnlyCollection<FolderTreePaneViewModel> canonicalPanes;
    private FolderTreePaneViewModel? selectedPane;

    public FolderTreeWorkspaceViewModel(
        AudioLocationPresentationService locations,
        IUserSettingsStore userSettingsStore)
    {
        this.locations = locations;
        this.userSettingsStore = userSettingsStore;
        var panes = locations.Current.Roots
            .OrderBy(root => RootOrder(root.Key))
            .Select(root => new FolderTreePaneViewModel(
                root.Key,
                root.DisplayName,
                root.RootPath,
                root.Key,
                RefreshAsync,
                RequestDetach,
                RequestReattach,
                RequestOpenRow,
                SaveColumnWidth))
            .ToList();
        panes.Add(new FolderTreePaneViewModel(
            "Unknown",
            "Unknown",
            "Catalog tracks without a verified filepath",
            null,
            RefreshAsync,
            RequestDetach,
            RequestReattach,
            RequestOpenRow,
            SaveColumnWidth));
        canonicalPanes = panes;
        DockedPanes = new ObservableCollection<FolderTreePaneViewModel>(panes);
        LoadStoredState();
        selectedPane = FindStoredSelectedPane() ?? DockedPanes.First();
        locations.LocationsChanged += HandleLocationsChanged;
        ReloadRows();
    }

    public event EventHandler<FolderTreePaneViewModel>? DetachRequested;
    public event EventHandler<FolderTreePaneViewModel>? ReattachRequested;
    public event EventHandler<FolderTreeRowViewModel>? RowOpenRequested;

    public ObservableCollection<FolderTreePaneViewModel> DockedPanes { get; }
    public IReadOnlyCollection<FolderTreePaneViewModel> AllPanes => canonicalPanes;

    public FolderTreePaneViewModel? SelectedPane
    {
        get => selectedPane;
        set
        {
            if (SetProperty(ref selectedPane, value) && value is not null)
            {
                SaveSelectedPane();
            }
        }
    }

    public void ReloadRows()
    {
        var state = locations.Current;
        var catalogByTrackId = state.CatalogTracks.ToDictionary(track => track.TrackId);

        foreach (var pane in canonicalPanes)
        {
            if (pane.IsUnknown)
            {
                pane.SetRows(BuildUnknownRows(state));
                pane.StatusText = $"{pane.Rows.Count} catalog tracks without a verified filepath";
                continue;
            }

            var root = state.Roots.Single(candidate =>
                string.Equals(candidate.Key, pane.RootKey, StringComparison.OrdinalIgnoreCase));
            var rows = state.TrackLocations
                .Where(location => string.Equals(
                    location.DiscLocation.RootKey,
                    pane.RootKey,
                    StringComparison.OrdinalIgnoreCase))
                .Select(location => BuildLocationRow(root, location, catalogByTrackId))
                .Concat(BuildDiscOnlyRows(state, root))
                .Concat(pane.LastScanIssues.Select(issue => BuildIssueRow(root, issue)))
                .ToArray();
            pane.SetRows(rows);
            pane.StatusText = root.IsUnavailable
                ? $"Unavailable root — showing {rows.Length} last-known rows"
                : $"{rows.Length} last-known SQL rows — refresh explicitly to verify";
        }
    }

    public void Detach(FolderTreePaneViewModel pane)
    {
        if (pane.IsDetached || !DockedPanes.Contains(pane))
        {
            return;
        }

        if (ReferenceEquals(SelectedPane, pane))
        {
            SelectedPane = DockedPanes.FirstOrDefault(candidate => candidate != pane);
        }

        if (!DockedPanes.Remove(pane))
        {
            return;
        }

        pane.IsDetached = true;
    }

    public void Reattach(FolderTreePaneViewModel pane)
    {
        if (!pane.IsDetached)
        {
            return;
        }

        pane.IsDetached = false;
        var targetIndex = canonicalPanes.TakeWhile(candidate => candidate != pane)
            .Count(candidate => !candidate.IsDetached);
        DockedPanes.Insert(targetIndex, pane);
        SelectedPane = pane;
    }

    private async Task RefreshAsync(FolderTreePaneViewModel pane, bool selectedOnly)
    {
        var cancellationToken = pane.BeginRefresh();

        try
        {
            var state = locations.Current;
            var selectedTrackIds = selectedOnly
                ? pane.SelectedRows.Where(row => row.TrackId.HasValue).Select(row => row.TrackId!.Value).ToHashSet()
                : null;
            var tracks = state.CatalogTracks
                .Where(track => selectedTrackIds is null || selectedTrackIds.Contains(track.TrackId))
                .ToArray();
            var rootKeys = pane.RootKey is null ? null : new[] { pane.RootKey };
            var scope = pane.RootKey is not null && !selectedOnly
                ? AudioLocationScanScope.Root
                : AudioLocationScanScope.Selected;
            var progress = new Progress<AudioLocationScanProgress>(value =>
            {
                pane.StatusText = $"Scanning… {value.DiscLocationsFound} folders, {value.TrackLocationsFound} tracks";
            });
            var outcome = await locations.RefreshAsync(
                tracks,
                rootKeys,
                scope,
                progress,
                cancellationToken);
            foreach (var result in outcome.Results)
            {
                var resultPane = canonicalPanes.Single(candidate => string.Equals(
                    candidate.RootKey,
                    result.RootKey,
                    StringComparison.OrdinalIgnoreCase));
                resultPane.SetLastScanIssues(result.Issues);
            }

            if (pane.IsUnknown)
            {
                pane.SetLastScanIssues(outcome.Results.SelectMany(result => result.Issues));
            }

            ReloadRows();
            pane.StatusText = $"Refresh complete: {outcome.TrackLocationsFound} tracks, {outcome.IssueCount} issues";
        }
        catch (OperationCanceledException)
        {
            pane.StatusText = "Refresh cancelled; committed results remain visible";
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Refresh failed: {exception.Message}";
        }
        finally
        {
            pane.EndRefresh();
        }
    }

    private static IEnumerable<FolderTreeRowViewModel> BuildUnknownRows(AudioLocationSnapshotState state)
    {
        foreach (var track in state.CatalogTracks)
        {
            var locations = state.TrackLocations
                .Where(location => location.CatalogTrackId == track.TrackId)
                .ToArray();
            if (locations.Any(location =>
                location.Status is AudioLocationStatus.Known or AudioLocationStatus.Conflict))
            {
                continue;
            }

            var status = locations.Any(location =>
                location.Status is AudioLocationStatus.Stale or AudioLocationStatus.Missing)
                ? "stale"
                : "unknown";
            yield return new FolderTreeRowViewModel(
                track.DiscId,
                track.DiscIndex,
                track.TrackId,
                track.TrackIndex,
                track.DiscTitle,
                track.Title,
                track.Genre,
                "Unknown",
                "unknown",
                "unknown",
                string.Empty,
                status,
                null);
        }
    }

    private static FolderTreeRowViewModel BuildLocationRow(
        AudioStorageRoot root,
        AudioTrackLocationObservation location,
        IReadOnlyDictionary<int, AudioCatalogTrack> catalogByTrackId)
    {
        catalogByTrackId.TryGetValue(location.CatalogTrackId ?? 0, out var track);
        return new FolderTreeRowViewModel(
            track?.DiscId ?? location.DiscLocation.CatalogDiscId,
            track?.DiscIndex ?? location.DiscLocation.ObservedDiscIndex,
            track?.TrackId,
            track?.TrackIndex ?? location.ObservedTrackIndex,
            track?.DiscTitle ?? "Unmatched disc",
            track?.Title ?? "Unmatched track",
            track?.Genre ?? "Unknown",
            root.DisplayName,
            Path.Combine(root.RootPath, location.DiscLocation.RelativeFolderPath),
            location.RelativeFilePath,
            FormatText(location.DiscLocation.NamingFormat),
            StatusText(location.Status),
            location);
    }

    private static IEnumerable<FolderTreeRowViewModel> BuildDiscOnlyRows(
        AudioLocationSnapshotState state,
        AudioStorageRoot root)
    {
        foreach (var discLocation in state.DiscLocations.Where(location => string.Equals(
                     location.RootKey,
                     root.Key,
                     StringComparison.OrdinalIgnoreCase)))
        {
            var hasTrackRows = state.TrackLocations.Any(trackLocation =>
                string.Equals(trackLocation.DiscLocation.RootKey, root.Key, StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                    trackLocation.DiscLocation.RelativeFolderPath,
                    discLocation.RelativeFolderPath,
                    StringComparison.OrdinalIgnoreCase));
            if (hasTrackRows)
            {
                continue;
            }

            var catalog = state.CatalogTracks.FirstOrDefault(track =>
                track.DiscId == discLocation.CatalogDiscId);
            yield return new FolderTreeRowViewModel(
                catalog?.DiscId ?? discLocation.CatalogDiscId,
                catalog?.DiscIndex ?? discLocation.ObservedDiscIndex,
                null,
                null,
                catalog?.DiscTitle ?? "Unmatched disc",
                catalog?.DiscTitle ?? "No matched FLAC track",
                catalog?.Genre ?? "Unknown",
                root.DisplayName,
                Path.Combine(root.RootPath, discLocation.RelativeFolderPath),
                "unknown",
                FormatText(discLocation.NamingFormat),
                StatusText(discLocation.Status),
                null);
        }
    }

    private static FolderTreeRowViewModel BuildIssueRow(
        AudioStorageRoot root,
        AudioLocationScanIssue issue) =>
        new(
            null,
            0,
            null,
            null,
            "Scan issue",
            issue.Message,
            "Unknown",
            root.DisplayName,
            issue.Path,
            string.Empty,
            string.Empty,
            StatusText(issue.Status),
            null);

    private void RequestDetach(FolderTreePaneViewModel pane) =>
        DetachRequested?.Invoke(this, pane);

    private void RequestReattach(FolderTreePaneViewModel pane) =>
        ReattachRequested?.Invoke(this, pane);

    private void RequestOpenRow(FolderTreeRowViewModel row) =>
        RowOpenRequested?.Invoke(this, row);

    private void HandleLocationsChanged(object? sender, EventArgs e) => ReloadRows();

    private static int RootOrder(string key) => key switch
    {
        "NeoclassicalCdRip" => 0,
        "NeoclassicalMusic" => 1,
        "NeoclassicalMusicLessGood" => 2,
        _ => 10
    };

    private void LoadStoredState()
    {
        var state = userSettingsStore.LoadUiState();
        if (state?.FolderTreeColumnWidths is null)
        {
            return;
        }

        foreach (var pane in canonicalPanes)
        {
            if (state.FolderTreeColumnWidths.TryGetValue(pane.Key, out var widths))
            {
                foreach (var width in widths.Where(width => double.IsFinite(width.Value) && width.Value >= 40))
                {
                    pane.ColumnWidths[width.Key] = width.Value;
                }
            }
        }
    }

    private FolderTreePaneViewModel? FindStoredSelectedPane()
    {
        var selectedKey = userSettingsStore.LoadUiState()?.FolderTreeSelectedTabKey;
        return canonicalPanes.FirstOrDefault(pane => string.Equals(
            pane.Key,
            selectedKey,
            StringComparison.OrdinalIgnoreCase));
    }

    private void SaveSelectedPane()
    {
        if (SelectedPane is null)
        {
            return;
        }

        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.FolderTreeSelectedTabKey = SelectedPane.Key;
        userSettingsStore.SaveUiState(state);
    }

    private void SaveColumnWidth(FolderTreePaneViewModel pane, string columnName, double width)
    {
        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.FolderTreeColumnWidths ??= new Dictionary<string, Dictionary<string, double>>(
            StringComparer.Ordinal);
        if (!state.FolderTreeColumnWidths.TryGetValue(pane.Key, out var widths))
        {
            widths = new Dictionary<string, double>(StringComparer.Ordinal);
            state.FolderTreeColumnWidths[pane.Key] = widths;
        }

        widths[columnName] = width;
        userSettingsStore.SaveUiState(state);
    }

    private static string FormatText(AudioFolderNamingFormat format) => format switch
    {
        AudioFolderNamingFormat.TrailingHash => "#dddd",
        AudioFolderNamingFormat.Leading => "dddd first",
        AudioFolderNamingFormat.LegacyParenthetical => "(dddd)",
        _ => format.ToString()
    };

    private static string StatusText(AudioLocationStatus status) => status switch
    {
        AudioLocationStatus.UnavailableRoot => "unavailable root",
        _ => status.ToString().ToLowerInvariant()
    };
}
