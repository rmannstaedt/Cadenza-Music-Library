using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryEditingService : IMusicLibraryEditingService
{
    private readonly IDiscRepository discRepository;

    public MusicLibraryEditingService(IDiscRepository discRepository)
    {
        this.discRepository = discRepository;
    }

    public async Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        var disc = await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken);
        return disc is null ? null : DiscEditorMapper.ToEditorModel(disc);
    }

    public async Task<EditorLookupModel> GetEditorLookupsAsync(
        string? genre,
        CancellationToken cancellationToken = default)
    {
        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var tracks = FilterTracksByGenre(discs.SelectMany(disc => disc.Tracks), genre).ToArray();

        return new EditorLookupModel(
            DistinctKnownValues(tracks.Select(track => track.Composer)),
            DistinctKnownValues(tracks.Select(track => track.Conductor)),
            DistinctKnownValues(tracks.Select(track => track.Orchestra)),
            DistinctKnownValues(tracks.SelectMany(track => SplitPerformers(track.PerformedBy))),
            DistinctKnownValues(discs.Select(disc => disc.Label)));
    }

    public async Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
    {
        MusicLibraryValidation.Validate(disc);

        if (await discRepository.DiscIndexExistsAsync(disc.DiscIndex, disc.Id, cancellationToken))
        {
            throw new MusicLibraryValidationException(new[] { "Disc id must be unique." });
        }

        await discRepository.UpdateDiscAsync(DiscEditorMapper.ToDomain(disc), cancellationToken);
    }

    public async Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default)
    {
        MusicLibraryValidation.Validate(CreateNewDiscValidationModel(disc));

        disc.DiscIndex = await discRepository.GetNextDiscIndexAsync(cancellationToken);
        var savedDisc = await discRepository.AddDiscAsync(DiscEditorMapper.ToDomain(disc), cancellationToken);
        var savedTrack = savedDisc.Tracks.Single();
        return new SavedTrackIdentity(savedDisc.Id, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> AddTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var disc = await GetRequiredDiscAsync(discId, cancellationToken);
        var validationModel = DiscEditorMapper.ToEditorModel(disc);
        validationModel.Tracks.Clear();
        validationModel.Tracks.Add(track);
        MusicLibraryValidation.Validate(validationModel);

        var savedTrack = await discRepository.AddTrackAsync(
            discId,
            DiscEditorMapper.ToDomainTrack(track),
            cancellationToken);

        return new SavedTrackIdentity(discId, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var validationModel = CreateSingleTrackValidationModel(disc, track);
        MusicLibraryValidation.Validate(validationModel);
        await EnsureDiscIndexIsUniqueAsync(disc, cancellationToken);

        await discRepository.UpdateDiscAsync(DiscEditorMapper.ToDomain(disc), cancellationToken);
        var savedTrack = await discRepository.AddTrackAsync(
            disc.Id,
            DiscEditorMapper.ToDomainTrack(track),
            cancellationToken);

        return new SavedTrackIdentity(disc.Id, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> UpdateTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var disc = await GetRequiredDiscAsync(discId, cancellationToken);
        var validationModel = DiscEditorMapper.ToEditorModel(disc);
        validationModel.Tracks.Clear();
        validationModel.Tracks.Add(track);
        MusicLibraryValidation.Validate(validationModel);

        var savedTrack = await discRepository.UpdateTrackAsync(
            discId,
            DiscEditorMapper.ToDomainTrack(track),
            cancellationToken);

        return new SavedTrackIdentity(discId, savedTrack.Id);
    }

    public async Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var saveModel = ReplaceTrack(disc, track);
        MusicLibraryValidation.Validate(saveModel);
        await EnsureDiscIndexIsUniqueAsync(saveModel, cancellationToken);

        await discRepository.UpdateDiscAsync(DiscEditorMapper.ToDomain(saveModel), cancellationToken);
        return new SavedTrackIdentity(saveModel.Id, track.Id);
    }

    public async Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
        TrackSelectionEditModel edit,
        CancellationToken cancellationToken = default)
    {
        var trackIds = edit.TrackIds
            .Where(trackId => trackId > 0)
            .Distinct()
            .ToArray();
        ValidateTrackSelectionEditRequest(edit, trackIds);

        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var selectedTracks = FindSelectedTracks(discs, trackIds).ToArray();

        if (selectedTracks.Length != trackIds.Length)
        {
            throw new MusicLibraryValidationException(new[] { "One or more selected tracks no longer exist." });
        }

        Disc? discToCreate = null;
        var discsToUpdate = new Dictionary<int, Disc>();
        var targetDiscId = default(int?);

        if (edit.ApplyDiscIndex)
        {
            var targetDisc = discs.SingleOrDefault(disc => disc.DiscIndex == edit.DiscIndex!.Value);

            if (targetDisc is null)
            {
                var sourceDiscs = selectedTracks
                    .Select(selection => selection.Disc)
                    .DistinctBy(disc => disc.Id)
                    .ToArray();

                if (sourceDiscs.Length != 1)
                {
                    throw new MusicLibraryValidationException(new[]
                    {
                        "A new disc index can only be created from tracks on one source disc."
                    });
                }

                discToCreate = CloneDiscTemplate(sourceDiscs[0], edit.DiscIndex!.Value);
                ApplyDiscFields(discToCreate, edit);
                targetDiscId = 0;
            }
            else
            {
                ApplyDiscFields(targetDisc, edit);
                AddDiscToUpdate(targetDisc, discsToUpdate);
                targetDiscId = targetDisc.Id;
            }
        }
        else
        {
            foreach (var sourceDisc in selectedTracks.Select(selection => selection.Disc).DistinctBy(disc => disc.Id))
            {
                ApplyDiscFields(sourceDisc, edit);
                AddDiscToUpdate(sourceDisc, discsToUpdate);
            }
        }

        var updatedTracks = selectedTracks
            .Select(selection => ApplySelectionEdit(
                selection.Track,
                edit,
                targetDiscId ?? selection.Track.DiscId))
            .ToArray();

        ValidateUpdatedTracks(selectedTracks, updatedTracks, discs, discToCreate);

        var savedTracks = await discRepository.UpdateDiscsAndTracksAsync(
            discsToUpdate.Values.ToArray(),
            updatedTracks,
            discToCreate,
            cancellationToken);
        var firstTrack = savedTracks.FirstOrDefault();
        return new TrackSelectionEditResult(
            savedTracks.Count,
            firstTrack?.DiscId,
            firstTrack?.TrackId);
    }

    public async Task<DeletePlanModel> PreviewDeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default)
    {
        return await CreateTrackDeletePlanAsync(trackIds, cancellationToken);
    }

    public async Task<DeletePlanModel> PreviewDeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        return await CreateDiscDeletePlanAsync(discId, cancellationToken);
    }

    public async Task<DeleteResultModel> DeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default)
    {
        var plan = await CreateTrackDeletePlanAsync(trackIds, cancellationToken);
        var discIdsToDelete = plan.Discs
            .Select(disc => disc.DiscId)
            .ToArray();
        var discIdSet = discIdsToDelete.ToHashSet();
        var trackIdsToDelete = plan.Tracks
            .Where(track => !discIdSet.Contains(track.DiscId))
            .Select(track => track.TrackId)
            .ToArray();

        await discRepository.DeleteTracksAndDiscsAsync(trackIdsToDelete, discIdsToDelete, cancellationToken);
        return new DeleteResultModel(plan.TrackCount, plan.DiscCount);
    }

    public async Task<DeleteResultModel> DeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        var plan = await CreateDiscDeletePlanAsync(discId, cancellationToken);

        await discRepository.DeleteTracksAndDiscsAsync(
            Array.Empty<int>(),
            plan.Discs.Select(disc => disc.DiscId).ToArray(),
            cancellationToken);
        return new DeleteResultModel(plan.TrackCount, plan.DiscCount);
    }

    private async Task<Domain.Entities.Disc> GetRequiredDiscAsync(
        int discId,
        CancellationToken cancellationToken)
    {
        return await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken)
            ?? throw new InvalidOperationException("The selected disc no longer exists.");
    }

    private async Task<DeletePlanModel> CreateTrackDeletePlanAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken)
    {
        var distinctTrackIds = trackIds
            .Where(trackId => trackId > 0)
            .Distinct()
            .ToArray();

        if (distinctTrackIds.Length == 0)
        {
            throw new MusicLibraryValidationException(new[] { "Select at least one track to delete." });
        }

        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var selectedTracks = FindSelectedTracks(discs, distinctTrackIds).ToArray();

        if (selectedTracks.Length != distinctTrackIds.Length)
        {
            throw new MusicLibraryValidationException(new[] { "One or more selected tracks no longer exist." });
        }

        var selectedTrackIdSet = distinctTrackIds.ToHashSet();
        var discsToDelete = selectedTracks
            .Select(selection => selection.Disc)
            .DistinctBy(disc => disc.Id)
            .Where(disc => disc.Tracks.All(track => selectedTrackIdSet.Contains(track.Id)))
            .Select(ToDeleteDiscModel)
            .ToArray();

        return new DeletePlanModel(
            selectedTracks.Select(selection => ToDeleteTrackModel(selection.Disc, selection.Track)).ToArray(),
            discsToDelete);
    }

    private async Task<DeletePlanModel> CreateDiscDeletePlanAsync(
        int discId,
        CancellationToken cancellationToken)
    {
        if (discId <= 0)
        {
            throw new MusicLibraryValidationException(new[] { "Select a disc to delete." });
        }

        var disc = await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken);

        if (disc is null)
        {
            throw new MusicLibraryValidationException(new[] { "The selected disc no longer exists." });
        }

        return new DeletePlanModel(
            disc.Tracks.Select(track => ToDeleteTrackModel(disc, track)).ToArray(),
            new[] { ToDeleteDiscModel(disc) });
    }

    private async Task EnsureDiscIndexIsUniqueAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken)
    {
        if (await discRepository.DiscIndexExistsAsync(disc.DiscIndex, disc.Id, cancellationToken))
        {
            throw new MusicLibraryValidationException(new[] { "Disc id must be unique." });
        }
    }

    private static DiscEditorModel CreateSingleTrackValidationModel(
        DiscEditorModel disc,
        TrackEditorModel track)
    {
        var validationModel = CloneDiscWithoutTracks(disc);
        validationModel.Tracks.Add(CloneTrack(track));
        return validationModel;
    }

    private static DiscEditorModel CreateNewDiscValidationModel(DiscEditorModel disc)
    {
        var validationModel = CloneDiscWithoutTracks(disc);
        validationModel.DiscIndex = 1;

        foreach (var track in disc.Tracks)
        {
            validationModel.Tracks.Add(CloneTrack(track));
        }

        return validationModel;
    }

    private static DiscEditorModel ReplaceTrack(
        DiscEditorModel disc,
        TrackEditorModel track)
    {
        var saveModel = CloneDiscWithoutTracks(disc);

        foreach (var existingTrack in disc.Tracks)
        {
            saveModel.Tracks.Add(existingTrack.Id == track.Id
                ? CloneTrack(track)
                : CloneTrack(existingTrack));
        }

        return saveModel;
    }

    private static DiscEditorModel CloneDiscWithoutTracks(DiscEditorModel disc)
    {
        return new DiscEditorModel
        {
            Id = disc.Id,
            DiscIndex = disc.DiscIndex,
            Title = disc.Title,
            Label = disc.Label,
            Quality = disc.Quality,
            NotesMarkdown = disc.NotesMarkdown
        };
    }

    private static TrackEditorModel CloneTrack(TrackEditorModel track)
    {
        return new TrackEditorModel
        {
            Id = track.Id,
            DiscId = track.DiscId,
            Genre = track.Genre,
            Composer = track.Composer,
            Opus = track.Opus,
            Title = track.Title,
            Conductor = track.Conductor,
            Orchestra = track.Orchestra,
            FiledUnder = track.FiledUnder,
            PerformedBy = track.PerformedBy,
            NotesMarkdown = track.NotesMarkdown
        };
    }

    private static void ValidateTrackSelectionEditRequest(
        TrackSelectionEditModel edit,
        IReadOnlyCollection<int> trackIds)
    {
        var errors = new List<string>();

        if (trackIds.Count == 0)
        {
            errors.Add("Select at least one track.");
        }

        if (!edit.ApplyGenre
            && !edit.ApplyPerformedBy
            && !edit.ApplyConductor
            && !edit.ApplyOrchestra
            && !edit.ApplyComposer
            && !edit.ApplyFiledUnder
            && !edit.ApplyTrackNotes
            && !edit.ApplyDiscTitle
            && !edit.ApplyDiscLabel
            && !edit.ApplyDiscQuality
            && !edit.ApplyDiscNotes
            && !edit.ApplyDiscIndex)
        {
            errors.Add("Choose at least one selection field to update.");
        }

        if (edit.ApplyDiscIndex && (!edit.DiscIndex.HasValue || edit.DiscIndex.Value <= 0))
        {
            errors.Add("CD index must be a positive number.");
        }

        if (errors.Count > 0)
        {
            throw new MusicLibraryValidationException(errors);
        }
    }

    private static IReadOnlyCollection<SelectedTrack> FindSelectedTracks(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<int> trackIds)
    {
        var selectedTrackIds = trackIds.ToHashSet();

        return discs
            .SelectMany(disc => disc.Tracks
                .Where(track => selectedTrackIds.Contains(track.Id))
                .Select(track => new SelectedTrack(disc, track)))
            .ToArray();
    }

    private static Track ApplySelectionEdit(
        Track source,
        TrackSelectionEditModel edit,
        int discId)
    {
        return new Track
        {
            Id = source.Id,
            DiscId = discId,
            Genre = edit.ApplyGenre ? EnumDisplay.ToTrackGenre(edit.Genre) : source.Genre,
            Composer = edit.ApplyComposer ? edit.Composer : source.Composer,
            Opus = source.Opus,
            Title = source.Title,
            Conductor = edit.ApplyConductor ? edit.Conductor : source.Conductor,
            Orchestra = edit.ApplyOrchestra ? edit.Orchestra : source.Orchestra,
            FiledUnder = edit.ApplyFiledUnder ? edit.FiledUnder : source.FiledUnder,
            PerformedBy = edit.ApplyPerformedBy ? edit.PerformedBy : source.PerformedBy,
            NotesMarkdown = edit.ApplyTrackNotes ? edit.TrackNotesMarkdown : source.NotesMarkdown
        };
    }

    private static void ApplyDiscFields(Disc disc, TrackSelectionEditModel edit)
    {
        if (edit.ApplyDiscTitle)
        {
            disc.Title = edit.DiscTitle;
        }

        if (edit.ApplyDiscLabel)
        {
            disc.Label = edit.DiscLabel;
        }

        if (edit.ApplyDiscQuality)
        {
            disc.Quality = EnumDisplay.ToDiscQuality(edit.DiscQuality);
        }

        if (edit.ApplyDiscNotes)
        {
            disc.NotesMarkdown = edit.DiscNotesMarkdown;
        }
    }

    private static void AddDiscToUpdate(
        Disc disc,
        IDictionary<int, Disc> discsToUpdate)
    {
        if (disc.Id > 0)
        {
            discsToUpdate[disc.Id] = disc;
        }
    }

    private static void ValidateUpdatedTracks(
        IReadOnlyList<SelectedTrack> originalTracks,
        IReadOnlyList<Track> updatedTracks,
        IReadOnlyCollection<Disc> existingDiscs,
        Disc? discToCreate)
    {
        for (var index = 0; index < updatedTracks.Count; index++)
        {
            var updatedTrack = updatedTracks[index];
            var validationDisc = GetValidationDisc(
                originalTracks[index],
                updatedTrack,
                existingDiscs,
                discToCreate);

            MusicLibraryValidation.Validate(validationDisc);
        }
    }

    private static DiscEditorModel GetValidationDisc(
        SelectedTrack originalTrack,
        Track updatedTrack,
        IReadOnlyCollection<Disc> existingDiscs,
        Disc? discToCreate)
    {
        var domainDisc = discToCreate is not null && updatedTrack.DiscId == 0
            ? discToCreate
            : existingDiscs.SingleOrDefault(disc => disc.Id == updatedTrack.DiscId)
                ?? originalTrack.Disc;
        var validationDisc = DiscEditorMapper.ToEditorModel(domainDisc);
        validationDisc.Tracks.Clear();
        validationDisc.Tracks.Add(TrackToEditorModel(updatedTrack));
        return validationDisc;
    }

    private static TrackEditorModel TrackToEditorModel(Track track)
    {
        return new TrackEditorModel
        {
            Id = track.Id,
            DiscId = track.DiscId,
            Genre = EnumDisplay.FromTrackGenre(track.Genre),
            Composer = track.Composer,
            Opus = track.Opus,
            Title = track.Title,
            Conductor = track.Conductor,
            Orchestra = track.Orchestra,
            FiledUnder = track.FiledUnder,
            PerformedBy = track.PerformedBy,
            NotesMarkdown = track.NotesMarkdown
        };
    }

    private static Disc CloneDiscTemplate(Disc source, int discIndex)
    {
        return new Disc
        {
            DiscIndex = discIndex,
            Title = source.Title,
            Label = source.Label,
            Quality = source.Quality,
            NotesMarkdown = source.NotesMarkdown
        };
    }

    private static IEnumerable<Track> FilterTracksByGenre(
        IEnumerable<Track> tracks,
        string? genre)
    {
        return Enum.TryParse<TrackGenre>(genre, ignoreCase: true, out var parsedGenre)
            && parsedGenre != TrackGenre.Unknown
            ? tracks.Where(track => track.Genre == parsedGenre)
            : tracks;
    }

    private static IReadOnlyCollection<string> DistinctKnownValues(IEnumerable<string?> values)
    {
        return values
            .Select(value => value?.Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase)
            .ToArray()!;
    }

    private static IEnumerable<string> SplitPerformers(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static DeleteTrackModel ToDeleteTrackModel(Disc disc, Track track)
    {
        return new DeleteTrackModel(track.Id, disc.Id, disc.DiscIndex, disc.Title, track.Title);
    }

    private static DeleteDiscModel ToDeleteDiscModel(Disc disc)
    {
        return new DeleteDiscModel(disc.Id, disc.DiscIndex, disc.Title, disc.Tracks.Count);
    }

    private sealed record SelectedTrack(Disc Disc, Track Track);
}
