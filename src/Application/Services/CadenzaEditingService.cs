using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Validates editor drafts and coordinates catalog saves, deletion, and refreshes required by the editor.
public sealed class CadenzaEditingService : ICadenzaEditingService
{
    private readonly IDiscRepository discRepository;
    private readonly CadenzaDeleteService deleteService;
    private readonly IAudioLocationSnapshotPublisher? snapshotPublisher;
    private readonly IAudioLocationOperationAdmission operationAdmission;
    private readonly GenreCatalog? genreCatalog;

    private GenreCatalogSnapshot Genres => genreCatalog?.Current ?? GenreCatalogSnapshot.Default;

    // Shares the catalog persistence and filepath admission boundaries with the editor's delete workflow.
    public CadenzaEditingService(
        IDiscRepository discRepository,
        IAudioLocationOperationAdmission operationAdmission,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null,
        GenreCatalog? genreCatalog = null)
    {
        this.discRepository = discRepository;
        this.snapshotPublisher = snapshotPublisher;
        this.operationAdmission = operationAdmission;
        this.genreCatalog = genreCatalog;
        deleteService = new CadenzaDeleteService(discRepository, operationAdmission);
    }

    // Maps the saved disc to a detached form draft so ordinary editor changes start from its current values.
    public async Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        var disc = await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken);
        return disc is null ? null : DiscEditorMapper.ToEditorModel(disc, Genres);
    }

    // Collects catalog suggestions, applying the selected genre to track fields and retaining disc-level labels.
    public async Task<EditorLookupModel> GetEditorLookupsAsync(
        string? genre,
        CancellationToken cancellationToken = default)
    {
        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var tracks = FilterTracksByGenre(discs.SelectMany(disc => disc.Tracks), genre, Genres).ToArray();

        return new EditorLookupModel(
            DistinctKnownValues(tracks.Select(track => track.Composer)),
            DistinctKnownValues(tracks.Select(track => track.Conductor)),
            DistinctKnownValues(tracks.Select(track => track.Orchestra)),
            DistinctKnownValues(tracks.SelectMany(track => SplitPerformers(track.PerformedBy))),
            DistinctKnownValues(discs.Select(disc => disc.Label)));
    }

    // Validates the disc and checks its number before persisting any metadata or location-sensitive change.
    public async Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
    {
        var catalog = Genres;
        CadenzaValidation.Validate(disc, catalog);

        if (await discRepository.DiscIndexExistsAsync(disc.DiscIndex, disc.Id, cancellationToken))
        {
            throw new CadenzaValidationException(new[] { "Disc id must be unique." });
        }

        await SaveDiscUnderAdmissionAsync(disc, catalog, cancellationToken);
        await PublishSnapshotAsync(cancellationToken);
    }

    // Creates the disc and first track as one insert, retaining portable IDs for confirmation on retry.
    public async Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default)
    {
        var catalog = Genres;
        CadenzaValidation.Validate(CreateNewDiscValidationModel(disc), catalog);

        var discToSave = DiscEditorMapper.ToDomain(disc, catalog);
        discToSave.DiscIndex = 0;
        var trackPortableId = discToSave.Tracks.Single().PortableId;
        Disc savedDisc;
        await using (await operationAdmission.AcquireAsync(cancellationToken))
        {
            savedDisc = await discRepository.AddDiscAsync(discToSave, cancellationToken);
        }
        await PublishSnapshotAsync(cancellationToken);
        var savedTrack = savedDisc.Tracks.Single(track => track.PortableId == trackPortableId);
        return new SavedTrackIdentity(savedDisc.Id, savedTrack.Id);
    }

    // Validates the new track against its saved disc before appending it and returning its identity.
    public async Task<SavedTrackIdentity> AddTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var disc = await GetRequiredDiscAsync(discId, cancellationToken);
        var catalog = Genres;
        var validationModel = DiscEditorMapper.ToEditorModel(disc, catalog);
        validationModel.Tracks.Clear();
        validationModel.Tracks.Add(track);
        CadenzaValidation.Validate(validationModel, catalog);

        var savedTrack = await discRepository.AddTrackAsync(
            discId,
            DiscEditorMapper.ToDomainTrack(track, catalog),
            cancellationToken);

        await PublishSnapshotAsync(cancellationToken);

        return new SavedTrackIdentity(discId, savedTrack.Id);
    }

    // Validates the edited disc and new track together before committing both sections as one save.
    public async Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var validationModel = CreateSingleTrackValidationModel(disc, track);
        var catalog = Genres;
        CadenzaValidation.Validate(validationModel, catalog);
        await EnsureDiscIndexIsUniqueAsync(disc, cancellationToken);

        Track savedTrack;
        await using (var lease = await AcquireIfRenumberingAsync(disc, cancellationToken))
        {
            savedTrack = await discRepository.UpdateDiscAndAddTrackAsync(
                DiscEditorMapper.ToDomain(disc, catalog),
                DiscEditorMapper.ToDomainTrack(track, catalog),
                cancellationToken,
                allowLocationChanges: lease is not null);
        }

        await PublishSnapshotAsync(cancellationToken);

        return new SavedTrackIdentity(disc.Id, savedTrack.Id);
    }

    // Validates the track against the current disc and respects the draft's explicit genre-edit choice.
    public async Task<SavedTrackIdentity> UpdateTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var disc = await GetRequiredDiscAsync(discId, cancellationToken);
        var catalog = Genres;
        var validationModel = DiscEditorMapper.ToEditorModel(disc, catalog);
        validationModel.Tracks.Clear();
        validationModel.Tracks.Add(track);
        CadenzaValidation.Validate(validationModel, catalog);

        var savedTrack = await discRepository.UpdateTrackAsync(
            discId,
            DiscEditorMapper.ToDomainTrack(track, catalog),
            cancellationToken,
            applyGenre: track.ApplyGenre ?? true);

        await PublishSnapshotAsync(cancellationToken);

        return new SavedTrackIdentity(discId, savedTrack.Id);
    }

    // Validates both edits together and limits which tracks receive a disc-driven genre update.
    public async Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        var saveModel = ReplaceTrack(disc, track);
        var catalog = Genres;
        CadenzaValidation.Validate(saveModel, catalog);
        await EnsureDiscIndexIsUniqueAsync(saveModel, cancellationToken);

        IReadOnlyCollection<int>? genreTrackIds = track.ApplyGenre switch
        {
            true => [track.Id],
            false => [],
            null => null
        };
        await SaveDiscUnderAdmissionAsync(saveModel, catalog, cancellationToken, genreTrackIds);
        await PublishSnapshotAsync(cancellationToken);
        return new SavedTrackIdentity(saveModel.Id, track.Id);
    }

    // Applies only the approved fields, validates every affected track, and commits the selection in a single batch.
    public async Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
        TrackSelectionEditModel edit,
        CancellationToken cancellationToken = default)
    {
        var trackIds = edit.TrackIds
            .Where(trackId => trackId > 0)
            .Distinct()
            .ToArray();
        ValidateTrackSelectionEditRequest(edit, trackIds);

        await using var lease = edit.ApplyDiscIndex
            ? await operationAdmission.AcquireAsync(cancellationToken)
            : null;
        var discs = await discRepository.GetDiscsWithTracksAsync(null, cancellationToken);
        var selectedTracks = FindSelectedTracks(discs, trackIds).ToArray();

        if (selectedTracks.Length != trackIds.Length)
        {
            throw new CadenzaValidationException(new[] { "One or more selected tracks no longer exist." });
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
                    throw new CadenzaValidationException(new[]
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

        var catalog = Genres;
        var updatedTracks = selectedTracks
            .Select(selection => ApplySelectionEdit(
                selection.Track,
                edit,
                targetDiscId ?? selection.Track.DiscId,
                catalog))
            .ToArray();

        ValidateUpdatedTracks(selectedTracks, updatedTracks, discs, discToCreate, catalog);

        var savedTracks = await discRepository.UpdateDiscsAndTracksAsync(
            discsToUpdate.Values.ToArray(),
            updatedTracks,
            discToCreate,
            cancellationToken,
            allowLocationChanges: lease is not null,
            applyGenre: edit.ApplyGenre);
        await PublishSnapshotAsync(cancellationToken);
        var firstTrack = savedTracks.FirstOrDefault();
        return new TrackSelectionEditResult(
            savedTracks.Count,
            firstTrack?.DiscId,
            firstTrack?.TrackId);
    }

    // Lets the workspace preview a track deletion without changing catalog state.
    public async Task<DeletePlanModel> PreviewDeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default)
    {
        return await deleteService.PreviewDeleteTracksAsync(trackIds, cancellationToken);
    }

    // Lets the workspace display the selected disc and associated track removals for confirmation.
    public async Task<DeletePlanModel> PreviewDeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        return await deleteService.PreviewDeleteDiscAsync(discId, cancellationToken);
    }

    // Applies the confirmed track selection and refreshes filepath evidence for open views.
    public async Task<DeleteResultModel> DeleteTracksAsync(
        IReadOnlyCollection<int> trackIds,
        CancellationToken cancellationToken = default)
    {
        var result = await deleteService.DeleteTracksAsync(trackIds, cancellationToken);
        await PublishSnapshotAsync(cancellationToken);
        return result;
    }

    // Deletes the confirmed disc and refreshes the snapshot used by audio actions.
    public async Task<DeleteResultModel> DeleteDiscAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        var result = await deleteService.DeleteDiscAsync(discId, cancellationToken);
        await PublishSnapshotAsync(cancellationToken);
        return result;
    }

    private Task PublishSnapshotAsync(CancellationToken cancellationToken) =>
        snapshotPublisher?.PublishAsync(cancellationToken) ?? Task.CompletedTask;

    // Checks whether the disc number changes before taking the location lease required for a renumbering.
    private async Task SaveDiscUnderAdmissionAsync(
        DiscEditorModel disc,
        GenreCatalogSnapshot catalog,
        CancellationToken cancellationToken,
        IReadOnlyCollection<int>? genreTrackIds = null)
    {
        await using var lease = await AcquireIfRenumberingAsync(disc, cancellationToken);
        await discRepository.UpdateDiscAsync(
            DiscEditorMapper.ToDomain(disc, catalog), cancellationToken, allowLocationChanges: lease is not null,
            genreTrackIds: genreTrackIds);
    }

    private async ValueTask<IAsyncDisposable?> AcquireIfRenumberingAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken)
    {
        var savedDisc = await discRepository.GetDiscWithTracksByIdAsync(disc.Id, cancellationToken);
        return savedDisc is not null && savedDisc.DiscIndex != disc.DiscIndex
            ? await operationAdmission.AcquireAsync(cancellationToken)
            : null;
    }

    private async Task<Domain.Entities.Disc> GetRequiredDiscAsync(
        int discId,
        CancellationToken cancellationToken)
    {
        return await discRepository.GetDiscWithTracksByIdAsync(discId, cancellationToken)
            ?? throw new InvalidOperationException("The selected disc no longer exists.");
    }

    private async Task EnsureDiscIndexIsUniqueAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken)
    {
        if (await discRepository.DiscIndexExistsAsync(disc.DiscIndex, disc.Id, cancellationToken))
        {
            throw new CadenzaValidationException(new[] { "Disc id must be unique." });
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
            Media = disc.Media,
            Title = disc.Title,
            Label = disc.Label,
            Quality = disc.Quality,
            FiledUnder = disc.FiledUnder,
            FileFormat = disc.FileFormat,
            FileSampleRate = disc.FileSampleRate,
            FileBitDepth = disc.FileBitDepth,
            FileCodec = disc.FileCodec,
            FileBitRate = disc.FileBitRate,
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
            && !edit.ApplyTrackTitle
            && !edit.ApplyTrackOpus
            && !edit.ApplyTrackNotes
            && !edit.ApplyDiscTitle
            && !edit.ApplyDiscMedia
            && !edit.ApplyDiscLabel
            && !edit.ApplyDiscQuality
            && !edit.ApplyDiscFiledUnder
            && !edit.ApplyDiscFileFormat
            && !edit.ApplyDiscFileSampleRate
            && !edit.ApplyDiscFileBitDepth
            && !edit.ApplyDiscFileCodec
            && !edit.ApplyDiscFileBitRate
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
            throw new CadenzaValidationException(errors);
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
        int discId,
        GenreCatalogSnapshot catalog)
    {
        return new Track
        {
            Id = source.Id,
            PortableId = source.PortableId,
            DiscId = discId,
            Genre = edit.ApplyGenre ? catalog.Resolve(edit.Genre) : source.Genre,
            Composer = edit.ApplyComposer ? edit.Composer : source.Composer,
            Opus = edit.ApplyTrackOpus ? edit.TrackOpus : source.Opus,
            Title = edit.ApplyTrackTitle ? edit.TrackTitle : source.Title,
            Conductor = edit.ApplyConductor ? edit.Conductor : source.Conductor,
            Orchestra = edit.ApplyOrchestra ? edit.Orchestra : source.Orchestra,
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

        if (edit.ApplyDiscMedia)
        {
            disc.Media = EnumDisplay.ToDiscMedia(edit.DiscMedia);
        }

        if (edit.ApplyDiscLabel)
        {
            disc.Label = edit.DiscLabel;
        }

        if (edit.ApplyDiscQuality)
        {
            disc.Quality = EnumDisplay.ToDiscQuality(edit.DiscQuality);
        }

        if (edit.ApplyDiscFiledUnder)
        {
            disc.FiledUnder = edit.DiscFiledUnder;
        }

        if (edit.ApplyDiscFileFormat)
        {
            disc.FileFormat = EnumDisplay.ToDiscFileFormat(edit.DiscFileFormat);
        }

        if (edit.ApplyDiscFileSampleRate)
        {
            disc.FileSampleRate = edit.DiscFileSampleRate;
        }

        if (edit.ApplyDiscFileBitDepth)
        {
            disc.FileBitDepth = edit.DiscFileBitDepth;
        }

        if (edit.ApplyDiscFileCodec)
        {
            disc.FileCodec = edit.DiscFileCodec;
        }

        if (edit.ApplyDiscFileBitRate)
        {
            disc.FileBitRate = edit.DiscFileBitRate;
        }

        DiscMediaMetadataRules.NormalizeAudioFormatMetadata(disc);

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
        Disc? discToCreate,
        GenreCatalogSnapshot catalog)
    {
        for (var index = 0; index < updatedTracks.Count; index++)
        {
            var updatedTrack = updatedTracks[index];
            var validationDisc = GetValidationDisc(
                originalTracks[index],
                updatedTrack,
                existingDiscs,
                discToCreate,
                catalog);

            CadenzaValidation.Validate(validationDisc, catalog);
        }
    }

    private static DiscEditorModel GetValidationDisc(
        SelectedTrack originalTrack,
        Track updatedTrack,
        IReadOnlyCollection<Disc> existingDiscs,
        Disc? discToCreate,
        GenreCatalogSnapshot catalog)
    {
        var domainDisc = discToCreate is not null && updatedTrack.DiscId == 0
            ? discToCreate
            : existingDiscs.SingleOrDefault(disc => disc.Id == updatedTrack.DiscId)
                ?? originalTrack.Disc;
        var validationDisc = DiscEditorMapper.ToEditorModel(domainDisc, catalog);
        validationDisc.Tracks.Clear();
        validationDisc.Tracks.Add(DiscEditorMapper.ToEditorTrack(updatedTrack, catalog));
        return validationDisc;
    }

    // Creates an independent destination template so moving tracks into a new disc preserves the source metadata.
    private static Disc CloneDiscTemplate(Disc source, int discIndex)
    {
        return new Disc
        {
            DiscIndex = discIndex,
            Media = source.Media,
            Title = source.Title,
            Label = source.Label,
            Quality = source.Quality,
            FiledUnder = source.FiledUnder,
            FileFormat = source.FileFormat,
            FileSampleRate = source.FileSampleRate,
            FileBitDepth = source.FileBitDepth,
            FileCodec = source.FileCodec,
            FileBitRate = source.FileBitRate,
            NotesMarkdown = source.NotesMarkdown
        };
    }

    private static IEnumerable<Track> FilterTracksByGenre(
        IEnumerable<Track> tracks,
        string? genre,
        GenreCatalogSnapshot catalog)
    {
        var parsedGenre = catalog.Resolve(genre);
        return parsedGenre != TrackGenre.Unknown
            && (catalog.FindActive(parsedGenre) is not null || EnumDisplay.TryParseTrackGenre(genre, out _))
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

    // Keeps the owning disc with a selected track while a batch resolves destination and shared metadata edits.
    private sealed record SelectedTrack(Disc Disc, Track Track);
}
