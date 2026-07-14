using System.Security.Cryptography;
using System.Text;

namespace MusicLibrary.Application.Filesystem;

public sealed class AudioFolderTransformationPlanner
{
    private const int MaximumComponentLength = 255;
    private const int MaximumWindowsPathLength = 32767;
    private const int LegacyWindowsPathLength = 260;
    private static readonly IReadOnlySet<string> ReservedDeviceNames = new HashSet<string>(
        new[]
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        },
        StringComparer.OrdinalIgnoreCase);

    private readonly AudioFolderNameParser parser;
    private readonly AudioFolderNameFormatter formatter;

    public AudioFolderTransformationPlanner(
        AudioFolderNameParser parser,
        AudioFolderNameFormatter formatter)
    {
        this.parser = parser;
        this.formatter = formatter;
    }

    public AudioFolderTransformationPlan CreatePlan(
        AudioLocationSnapshotState state,
        IReadOnlyCollection<AudioFolderTransformationSelection> selections,
        IReadOnlyCollection<AudioFolderTransformationInspection> inspections,
        AudioFolderTransformationTarget target,
        Guid planId,
        DateTime createdAtUtc)
    {
        var roots = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var locations = state.DiscLocations
            .GroupBy(location => SelectionKey(location.RootKey, location.RelativeFolderPath),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var inspectionsBySelection = inspections
            .GroupBy(inspection => SelectionKey(inspection.RootKey, inspection.SourceRelativePath),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var entries = selections
            .DistinctBy(selection => SelectionKey(selection.RootKey, selection.SourceRelativePath),
                StringComparer.OrdinalIgnoreCase)
            .Select(selection => CreateEntry(
                state,
                selection,
                target,
                roots,
                locations,
                inspectionsBySelection))
            .ToArray();

        RejectNestedSelections(entries);
        return new AudioFolderTransformationPlan(planId, createdAtUtc, target, entries);
    }

    private AudioFolderTransformationPlanEntry CreateEntry(
        AudioLocationSnapshotState state,
        AudioFolderTransformationSelection selection,
        AudioFolderTransformationTarget target,
        IReadOnlyDictionary<string, AudioStorageRoot> roots,
        IReadOnlyDictionary<string, AudioDiscLocationObservation[]> locations,
        IReadOnlyDictionary<string, AudioFolderTransformationInspection[]> inspections)
    {
        var rejectionReasons = new List<string>();
        var warnings = new List<string>();
        var key = SelectionKey(selection.RootKey, selection.SourceRelativePath);
        roots.TryGetValue(selection.RootKey, out var root);
        locations.TryGetValue(key, out var locationCandidates);
        inspections.TryGetValue(key, out var inspectionCandidates);
        var location = locationCandidates?.Length == 1 ? locationCandidates[0] : null;
        var inspection = inspectionCandidates?.Length == 1 ? inspectionCandidates[0] : null;
        var sourceRelativePath = NormalizeRelativePath(selection.SourceRelativePath);
        var sourceName = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourceRelativePath));
        var parseResult = parser.Parse(sourceName, allowLegacyParenthetical: true);
        var identity = parseResult.Identity;
        var targetName = sourceName;

        if (root is null)
        {
            rejectionReasons.Add("The storage root is not configured.");
        }

        if (locationCandidates is { Length: > 1 })
        {
            rejectionReasons.Add("The last-known SQL inventory contains multiple observations for the selected folder.");
        }
        else if (location is null)
        {
            rejectionReasons.Add("The selected folder is not present in the last-known SQL inventory.");
        }
        else
        {
            if (location.CatalogDiscId is null)
            {
                rejectionReasons.Add("The folder is not associated with a current catalog disc.");
            }

            if (location.Status is not AudioLocationStatus.Known
                and not AudioLocationStatus.Unverified)
            {
                rejectionReasons.Add($"The folder status '{StatusText(location.Status)}' is not eligible for transformation.");
            }
        }

        if (parseResult.Status != AudioFolderIdentityParseStatus.Parsed || identity is null)
        {
            rejectionReasons.Add(parseResult.Reason ?? "The folder name does not contain one unambiguous supported Disc ID token.");
        }
        else
        {
            if (location is not null && identity.DiscIndex != location.ObservedDiscIndex)
            {
                rejectionReasons.Add("The folder name Disc ID differs from its last-known SQL observation.");
            }

            if (IsAlreadyTargetFormat(identity.Format, target))
            {
                rejectionReasons.Add("The folder already uses the requested Disc ID format.");
            }

            targetName = formatter.Format(identity, target);
        }

        ValidateTargetComponent(targetName, rejectionReasons);

        var parentRelativePath = Path.GetDirectoryName(sourceRelativePath);
        var targetRelativePath = string.IsNullOrEmpty(parentRelativePath)
            ? targetName
            : Path.Combine(parentRelativePath, targetName);
        var sourcePath = root is null
            ? sourceRelativePath
            : Path.GetFullPath(Path.Combine(root.RootPath, sourceRelativePath));
        var targetPath = root is null
            ? targetRelativePath
            : Path.GetFullPath(Path.Combine(root.RootPath, targetRelativePath));

        if (inspectionCandidates is { Length: > 1 })
        {
            rejectionReasons.Add("The selected folder produced multiple filesystem inspections.");
        }
        else if (inspection is null)
        {
            rejectionReasons.Add("The selected folder could not be inspected.");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(inspection.FailureReason))
            {
                rejectionReasons.Add(inspection.FailureReason);
            }

            if (!inspection.SourceExists)
            {
                rejectionReasons.Add("The source folder no longer exists.");
            }

            if (!inspection.IsWithinRoot)
            {
                rejectionReasons.Add("The source or target path escapes its configured storage root.");
            }

            if (inspection.ContainsReparsePoint)
            {
                rejectionReasons.Add("The source path or its inventory contains a reparse point.");
            }

            if (inspection.SiblingDirectoryNames.Any(name =>
                    !string.Equals(name, sourceName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(name, targetName, StringComparison.OrdinalIgnoreCase)))
            {
                rejectionReasons.Add("The target folder already exists beside the source folder.");
            }
        }

        var inventory = inspection?.Inventory ?? [];
        var physicalFilePaths = inventory
            .Where(entry => !entry.IsDirectory)
            .Select(entry => NormalizeRelativePath(entry.RelativePath))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var physicalFlacPaths = physicalFilePaths
            .Where(IsFlac)
            .ToArray();
        var expectedPhysicalPaths = state.AudioFileLocations
            .Where(file => string.Equals(file.DiscLocation.RootKey, selection.RootKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(
                    file.DiscLocation.RelativeFolderPath,
                    selection.SourceRelativePath,
                    StringComparison.OrdinalIgnoreCase))
            .Select(file => NormalizeRelativePath(file.RelativeFilePath))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (!physicalFlacPaths.SequenceEqual(expectedPhysicalPaths, StringComparer.OrdinalIgnoreCase))
        {
            rejectionReasons.Add("The physical FLAC inventory differs from the last-known SQL inventory; refresh the folder first.");
        }

        var longestSourcePathLength = LongestPathLength(sourcePath, inventory);
        var longestTargetPathLength = LongestPathLength(targetPath, inventory);
        if (longestTargetPathLength > MaximumWindowsPathLength)
        {
            rejectionReasons.Add($"The transformed folder would exceed the Windows {MaximumWindowsPathLength}-character path limit.");
        }
        else if (longestTargetPathLength >= LegacyWindowsPathLength)
        {
            warnings.Add("The transformed folder contains a path of 260 characters or more; long-path-aware tools are required.");
        }

        return new AudioFolderTransformationPlanEntry(
            CreateEntryId(selection.RootKey, sourceRelativePath),
            selection.RootKey,
            root?.Role ?? AudioStorageRootRole.Secondary,
            sourceRelativePath,
            targetRelativePath,
            sourcePath,
            targetPath,
            identity,
            location?.CatalogDiscId,
            location?.ObservedDiscIndex ?? identity?.DiscIndex ?? 0,
            physicalFilePaths,
            CreateInventoryFingerprint(inventory),
            sourceName.Length,
            targetName.Length,
            longestSourcePathLength,
            longestTargetPathLength,
            warnings.Distinct(StringComparer.Ordinal).ToArray(),
            rejectionReasons.Distinct(StringComparer.Ordinal).ToArray());
    }

    private static void RejectNestedSelections(AudioFolderTransformationPlanEntry[] entries)
    {
        for (var firstIndex = 0; firstIndex < entries.Length; firstIndex++)
        {
            for (var secondIndex = firstIndex + 1; secondIndex < entries.Length; secondIndex++)
            {
                if (!PathsOverlap(entries[firstIndex].SourcePath, entries[secondIndex].SourcePath))
                {
                    continue;
                }

                entries[firstIndex] = Reject(entries[firstIndex],
                    "The selection contains nested disc folders; transform them separately.");
                entries[secondIndex] = Reject(entries[secondIndex],
                    "The selection contains nested disc folders; transform them separately.");
            }
        }
    }

    private static bool PathsOverlap(string first, string second)
    {
        var firstPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(first));
        var secondPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(second));
        return IsDescendant(firstPath, secondPath) || IsDescendant(secondPath, firstPath);
    }

    private static bool IsDescendant(string parent, string candidate) =>
        candidate.StartsWith(
            parent + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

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

    private static void ValidateTargetComponent(string component, ICollection<string> rejectionReasons)
    {
        if (component.Length > MaximumComponentLength)
        {
            rejectionReasons.Add($"The target folder name exceeds the {MaximumComponentLength}-character component limit.");
        }

        if (component.Length == 0
            || component.EndsWith(' ')
            || component.EndsWith('.')
            || component.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            rejectionReasons.Add("The target folder name is not valid on Windows.");
        }

        var deviceName = component.Split('.')[0];
        if (ReservedDeviceNames.Contains(deviceName))
        {
            rejectionReasons.Add("The target folder name is a reserved Windows device name.");
        }
    }

    private static int LongestPathLength(
        string folderPath,
        IReadOnlyCollection<AudioFolderInventoryEntry> inventory)
    {
        var longest = folderPath.Length;
        foreach (var entry in inventory)
        {
            longest = Math.Max(longest, Path.Combine(folderPath, entry.RelativePath).Length);
        }

        return longest;
    }

    private static string CreateInventoryFingerprint(IReadOnlyCollection<AudioFolderInventoryEntry> inventory)
    {
        var text = string.Join(
            "\n",
            inventory
                .OrderBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.IsDirectory)
                .Select(entry => string.Join(
                    "|",
                    entry.IsDirectory ? "D" : "F",
                    NormalizeRelativePath(entry.RelativePath).ToUpperInvariant(),
                    entry.Length?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                    entry.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string CreateEntryId(string rootKey, string relativePath)
    {
        var identity = $"{rootKey.ToUpperInvariant()}\0{NormalizeRelativePath(relativePath).ToUpperInvariant()}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..24];
    }

    private static bool IsAlreadyTargetFormat(
        AudioFolderNamingFormat format,
        AudioFolderTransformationTarget target) =>
        target switch
        {
            AudioFolderTransformationTarget.TrailingHash => format == AudioFolderNamingFormat.TrailingHash,
            AudioFolderTransformationTarget.Leading => format == AudioFolderNamingFormat.Leading,
            _ => false
        };

    private static bool IsFlac(string path) =>
        string.Equals(Path.GetExtension(path), ".flac", StringComparison.OrdinalIgnoreCase);

    private static string SelectionKey(string rootKey, string relativePath) =>
        $"{rootKey}\0{NormalizeRelativePath(relativePath)}";

    private static string NormalizeRelativePath(string path) =>
        path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .TrimStart(Path.DirectorySeparatorChar);

    private static string StatusText(AudioLocationStatus status) =>
        status.ToString().ToLowerInvariant();
}
