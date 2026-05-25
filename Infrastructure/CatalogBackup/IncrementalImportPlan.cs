using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Infrastructure.Backup;

internal sealed class IncrementalImportPlan
{
    public IncrementalImportPlan(
        MusicLibraryBackupDocument document,
        IReadOnlyDictionary<int, Disc> existingDiscsByDiscIndex)
    {
        Document = document;
        ExistingDiscsByDiscIndex = existingDiscsByDiscIndex;
    }

    public MusicLibraryBackupDocument Document { get; }

    public IReadOnlyDictionary<int, Disc> ExistingDiscsByDiscIndex { get; }

    public List<IncrementalDiscImport> AddedDiscs { get; } = [];

    public List<IncrementalDiscUpdate> UpdatedDiscs { get; } = [];

    public List<IncrementalTrackImport> AddedTracks { get; } = [];

    public List<IncrementalTrackUpdate> UpdatedTracks { get; } = [];

    public int SkippedDiscCount { get; set; }

    public int SkippedTrackCount { get; set; }

    public Disc? FindExistingDisc(int discIndex)
    {
        return ExistingDiscsByDiscIndex.TryGetValue(discIndex, out var existingDisc)
            ? existingDisc
            : null;
    }

    public MusicLibraryBackupImportResult ToResult()
    {
        return new MusicLibraryBackupImportResult(
            AddedDiscs.Count,
            UpdatedDiscs.Count,
            AddedTracks.Count,
            UpdatedTracks.Count,
            SkippedDiscCount,
            SkippedTrackCount);
    }

    public int NextDiscIndexAfterImportedDiscs()
    {
        var highestDiscIndex = AddedDiscs.Select(disc => disc.Source.DiscIndex)
            .Concat(UpdatedDiscs.Select(disc => disc.Source.DiscIndex))
            .DefaultIfEmpty(0)
            .Max();

        return highestDiscIndex + 1;
    }
}

internal sealed record IncrementalDiscImport(
    MusicLibraryBackupDisc Source,
    DateTime LastModifiedUtc);

internal sealed record IncrementalDiscUpdate(
    MusicLibraryBackupDisc Source,
    Disc ExistingDisc,
    DateTime LastModifiedUtc);

internal sealed record IncrementalTrackImport(
    MusicLibraryBackupDisc SourceDisc,
    MusicLibraryBackupTrack SourceTrack,
    DateTime LastModifiedUtc);

internal sealed record IncrementalTrackUpdate(
    MusicLibraryBackupDisc SourceDisc,
    MusicLibraryBackupTrack SourceTrack,
    Track ExistingTrack,
    DateTime LastModifiedUtc)
{
    public IncrementalTrackImport ToImport()
    {
        return new IncrementalTrackImport(
            SourceDisc,
            SourceTrack,
            LastModifiedUtc);
    }
}
