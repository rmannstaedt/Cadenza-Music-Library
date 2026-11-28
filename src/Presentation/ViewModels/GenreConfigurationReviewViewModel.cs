using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Shows the entire replacement and requires an explicit assignment for each retiring genre with tracks.
public sealed class GenreConfigurationReviewViewModel : ObservableObject
{
    private readonly GenreConfigurationReview review;
    private readonly Func<GenreConfigurationApproval, Task<GenreCatalogSnapshot>> apply;
    private string? error;
    private string? status;
    private bool isBusy;

    public GenreConfigurationReviewViewModel(GenreConfigurationReview review,
        Func<GenreConfigurationApproval, Task<GenreCatalogSnapshot>> apply, bool showAllFolders = false)
    {
        this.review = review;
        this.apply = apply;
        Details = Describe(review, showAllFolders).ToArray();
        Destinations = [new(TrackGenre.Unassigned, "Unassigned"), .. review.Desired.Genres
            .OrderBy(genre => genre.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(genre => new GenreDeleteDestination(genre.Key, genre.Name))];
        TrackChoices = review.Retirements.Where(retirement => retirement.Tracks > 0)
            .Select(retirement => new GenreRetirementChoice(retirement, () => ApplyCommand!.RaiseCanExecuteChanged()))
            .ToArray();
        ApplyCommand = new AsyncRelayCommand(ApplyAsync,
            () => CanClose && review.HasChanges && TrackChoices.All(choice => choice.Destination is not null));
    }

    public event EventHandler? Committed;
    public GenreCatalogSnapshot? CommittedCatalog { get; private set; }
    public IReadOnlyList<string> Details { get; }
    public IReadOnlyList<GenreDeleteDestination> Destinations { get; }
    public IReadOnlyList<GenreRetirementChoice> TrackChoices { get; }
    public bool HasTrackChoices => TrackChoices.Count > 0;
    public AsyncRelayCommand ApplyCommand { get; }
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public string? Status { get => status; private set => SetProperty(ref status, value); }
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanClose));
                ApplyCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public bool CanClose => !IsBusy;

    public async Task ExportCurrentAsync(Func<Task<string?>> export)
    {
        if (IsBusy)
        {
            return;
        }
        IsBusy = true;
        Error = null;
        Status = null;
        try
        {
            if (await export() is { } path)
            {
                Status = $"Source folders exported to '{path}'.";
            }
        }
        catch (Exception exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApplyAsync()
    {
        IsBusy = true;
        Error = null;
        Status = null;
        try
        {
            var destinations = TrackChoices.ToDictionary(choice => choice.Genre, choice => choice.Destination!.Key);
            CommittedCatalog = await apply(GenreConfigurationPlanner.Confirm(review, destinations));
        }
        catch (Exception exception)
        {
            Error = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
        if (CommittedCatalog is not null)
        {
            Committed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static IEnumerable<string> Describe(GenreConfigurationReview review, bool showAllFolders)
    {
        var previous = review.Saved.Catalog;
        var desired = new GenreCatalogSnapshot(review.Desired.Genres, review.Desired.TierLabels, review.Desired.Layout);
        if (!review.HasChanges)
        {
            yield return showAllFolders ? "The configuration matches the saved catalog." : "The CSV matches the saved source folders.";
        }
        else
        {
            var folders = $"Add {review.AddedSources.Count} and deactivate {review.ReleasedSources.Count} source folders.";
            yield return showAllFolders
                ? $"{review.ChangedGenres.Count} genre changes, {review.Retirements.Count} genre removals. {folders}" : folders;
            if (review.Desired.Sources.Count == 0 && review.ReleasedSources.Count > 0)
            {
                yield return "Applying this review will deactivate all saved source folders.";
            }
        }

        foreach (var role in AudioTierLabels.Roles.Where(role => previous.TierLabels.For(role) != desired.TierLabels.For(role)))
        {
            yield return $"Rename tier '{previous.TierLabels.For(role)}' to '{desired.TierLabels.For(role)}'.";
        }
        if (showAllFolders || !previous.NavigationLayout.SequenceEqual(desired.NavigationLayout))
        {
            yield return "Navigation order  " + string.Join(" → ", desired.NavigationLayout
                .Select(entry => entry.GenreKey is { } key ? desired.Display(new TrackGenre(key)) : entry.GetSpacerCharacter())
                .Prepend("Music"));
        }
        if (showAllFolders)
        {
            yield return "Tier names  " + string.Join(", ", AudioTierLabels.Roles.Select(desired.TierLabels.For));
        }
        foreach (var definition in review.ChangedGenres)
        {
            var existing = previous.Find(definition.Key);
            var action = existing is null ? $"Add '{definition.Name}'"
                : existing.IsRetired ? $"Reactivate '{definition.Name}'"
                : $"Update '{existing.Name}' to '{definition.Name}'";
            var credit = definition.CreditPolicy == GenreCreditPolicy.RequireComposerOrPerformer;
            yield return $"{action} as a {definition.Type} genre. " + (credit
                ? "Each track requires a composer or performer." : "Composer and performer may both be blank.");
            var missing = credit ? review.AffectedTracks.Count(track => track.Genre == definition.Key
                && string.IsNullOrWhiteSpace(track.Track.Composer) && string.IsNullOrWhiteSpace(track.Track.PerformedBy)) : 0;
            if (missing > 0)
            {
                yield return $"{missing} tracks in '{definition.Name}' need a composer or performer.";
            }
        }
        foreach (var retirement in review.Retirements)
        {
            yield return $"Remove '{retirement.Genre.Name}' from navigation. {retirement.Tracks} tracks across {retirement.Discs} discs.";
        }
        foreach (var source in review.ReleasedSources)
        {
            yield return $"Deactivate {DescribeFolder(previous, source.GenreKey, source.Role, source.RootPath)}. Observation history is kept.";
        }
        var additions = review.AddedSources.ToHashSet();
        var nested = review.NestedSources.ToHashSet();
        foreach (var source in review.Desired.Sources)
        {
            var added = additions.Contains(source);
            var unavailable = review.Availability?.UnavailablePaths.Contains(source.Folder.Path) == true;
            if (!added && !showAllFolders && !unavailable && !nested.Contains(source))
            {
                continue;
            }
            var action = added ? "Add" : "Keep";
            var availability = unavailable ? " Folder unavailable." : "";
            var ownership = nested.Contains(source) ? " This nested folder owns its subtree." : "";
            yield return $"{action} {DescribeFolder(desired, source.Genre, source.Folder.Tier, source.Folder.Path)}.{availability}{ownership}";
        }
    }

    private static string DescribeFolder(GenreCatalogSnapshot catalog, TrackGenre? genre, AudioStorageRootRole role, string path)
    {
        var owner = genre is { } key ? $"genre '{catalog.Display(key)}'" : "no genre";
        return $"{catalog.TierLabels.For(role)} folder '{path}' ({owner})";
    }
}

// Collects the destination that the owner selects for a retiring genre's existing tracks.
public sealed class GenreRetirementChoice(GenreRetirement retirement, Action changed) : ObservableObject
{
    private GenreDeleteDestination? destination;

    public TrackGenre Genre => retirement.Genre.Key;
    public string Label => $"{retirement.Genre.Name} ({retirement.Tracks} tracks)";

    public GenreDeleteDestination? Destination
    {
        get => destination;
        set
        {
            if (SetProperty(ref destination, value))
            {
                changed();
            }
        }
    }
}
