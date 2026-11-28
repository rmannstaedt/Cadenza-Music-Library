using Cadenza.Application.Filesystem;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Describes the complete desired configuration for a reviewed change or preset.
public sealed record GenreConfiguration(
    AudioTierLabels TierLabels,
    IReadOnlyList<GenreDefinition> Genres,
    IReadOnlyList<GenreNavigationEntry> Layout,
    IReadOnlyList<GenreConfigurationSource> Sources,
    bool UseDefaultLayout = false);

// Identifies a requested folder by its tier and optional genre, independently of the observation key.
public sealed record GenreConfigurationSource(TrackGenre? Genre, GenreSourceDraft Folder);

// Supplies the committed catalog and bindings so export and review can select the active set.
public sealed record GenreConfigurationInventory(GenreCatalogSnapshot Catalog, IReadOnlyList<AudioStorageBinding> Bindings);

// Captures the revisions of tracks whose credit or assignment the requested configuration can affect.
public sealed record GenreConfigurationTrack(TrackGenre Genre, GenreChangeTrack Track);

// Holds both sides of a complete replacement and the exact differences shown before approval.
public sealed record GenreConfigurationReview(
    Guid OperationId,
    string Signature,
    GenreConfigurationInventory Saved,
    GenreConfiguration Desired,
    IReadOnlyList<GenreDefinition> ChangedGenres,
    IReadOnlyList<GenreRetirement> Retirements,
    IReadOnlyList<AudioStorageRoot> ReleasedSources,
    IReadOnlyList<GenreConfigurationSource> AddedSources,
    IReadOnlyList<GenreConfigurationSource> NestedSources,
    IReadOnlyList<GenreConfigurationTrack> AffectedTracks)
{
    public GenreSourceAvailabilityCheck? Availability { get; init; }
    public bool HasChanges => ChangedGenres.Count > 0 || Retirements.Count > 0
        || ReleasedSources.Count > 0 || AddedSources.Count > 0 || Saved.Catalog.TierLabels != Desired.TierLabels
        || !Saved.Catalog.NavigationLayout.SequenceEqual(Desired.Layout)
        || (Desired.UseDefaultLayout && Saved.Catalog.CustomLayout is not null);
}

// Shows the owners of tracks that need an explicit destination before their genre can retire.
public sealed record GenreRetirement(GenreDefinition Genre, int Tracks, int Discs);

// Binds the reviewed configuration to the exact track dispositions and the commit receipt.
public sealed record GenreConfigurationApproval(
    GenreConfigurationReview Review, IReadOnlyDictionary<TrackGenre, TrackGenre> Reassignments, string Signature);

// Holds one source folder row before its names are resolved against the receiving catalog.
public sealed record GenreConfigurationImportRow(long Line, string TierName, string GenreName, string SourcePath);

// Carries the parsed rows and fingerprint so a changed file requires a fresh review.
public sealed record GenreConfigurationImport(IReadOnlyList<GenreConfigurationImportRow> Rows, string Fingerprint);

// Binds a file and its unresolved tier names to the catalog that supplies the available choices.
public sealed record GenreConfigurationImportDraft(string Path, GenreConfigurationImport File,
    GenreCatalogSnapshot Catalog, IReadOnlyList<string> UnmatchedTierNames);

// Keeps the file identity with the preview so the approved contents can be checked at apply time.
public sealed record GenreConfigurationFileReview(GenreConfigurationReview Review, string Path, string Fingerprint);
