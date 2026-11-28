namespace Cadenza.Application.Filesystem;

// Carries the physical track numbers for one folder in a disc's inventory.
public sealed record AudioFolderTrackInventory(
    int DiscIndex,
    string? SegmentSuffix,
    IReadOnlyCollection<int?> TrackNumbers);

// Compares two complete folder inventories already associated with the same catalog disc.
public static class AudioDiscMoveMatcher
{
    // Confirms that both sides of a proposed move account for the same complete physical track set.
    public static bool HaveMatchingTrackNumbers(
        IReadOnlyCollection<AudioFolderTrackInventory> source,
        IReadOnlyCollection<AudioFolderTrackInventory> destination)
    {
        if (source.Count == 0 || destination.Count == 0)
        {
            return false;
        }

        var discIndex = source.First().DiscIndex;
        var sourceNumbers = CollectTrackNumbers(source, discIndex);
        return sourceNumbers is not null
            && CollectTrackNumbers(destination, discIndex) is { } destinationNumbers
            && sourceNumbers.SetEquals(destinationNumbers);
    }

    // Rejects incomplete or duplicate evidence before comparing the combined track numbers across disc segments.
    private static HashSet<int>? CollectTrackNumbers(
        IReadOnlyCollection<AudioFolderTrackInventory> folders,
        int discIndex)
    {
        var trackNumbers = new HashSet<int>();
        var segments = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            if (folder.DiscIndex != discIndex || folder.TrackNumbers.Count == 0)
            {
                return null;
            }

            if (folders.Count > 1
                && (string.IsNullOrEmpty(folder.SegmentSuffix) || !segments.Add(folder.SegmentSuffix)))
            {
                return null;
            }

            foreach (var trackNumber in folder.TrackNumbers)
            {
                if (trackNumber is not > 0 || !trackNumbers.Add(trackNumber.Value))
                {
                    return null;
                }
            }
        }

        return trackNumbers;
    }
}
