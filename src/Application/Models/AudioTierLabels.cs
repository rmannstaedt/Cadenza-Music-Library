using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Models;

// Maps the catalog's stable storage roles and saved browsing scopes to editable display names.
public sealed record AudioTierLabels(string Curated, string Staging, string Secondary)
{
    public const int MaxLength = 64;
    public static AudioTierLabels Default { get; } = new("PRIME", "NEW", "2nd SORT");
    public static IReadOnlyList<AudioStorageRootRole> Roles { get; } = Array.AsReadOnly(new[]
    {
        AudioStorageRootRole.Curated, AudioStorageRootRole.Staging, AudioStorageRootRole.Secondary
    });

    public string For(AudioStorageRootRole role) => role switch
    {
        AudioStorageRootRole.Curated => Curated,
        AudioStorageRootRole.Staging => Staging,
        AudioStorageRootRole.Secondary => Secondary,
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public string For(LibraryDataScope scope) =>
        LibraryDataScopeClassifier.GetSelectedRootRole(scope) is { } role ? For(role) : "ALL";

    public AudioTierLabels Validate()
    {
        var labels = Roles.Select(role => For(role)?.Trim() ?? string.Empty).ToArray();
        if (labels.Any(label => label.Length == 0 || label.Length > MaxLength || label.Any(char.IsControl)))
        {
            throw new InvalidOperationException($"Enter a tier name of 1 to {MaxLength} characters for each tier.");
        }
        if (labels.Append("ALL").Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4)
        {
            throw new InvalidOperationException("Each tier must have a different name. ALL is reserved for the complete catalog.");
        }

        return new AudioTierLabels(labels[0], labels[1], labels[2]);
    }
}
