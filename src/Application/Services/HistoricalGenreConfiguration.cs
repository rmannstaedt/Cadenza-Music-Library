using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Reconstructs the owner's historical layout and F: paths for a reviewed reset.
public static class HistoricalGenreConfiguration
{
    public static GenreConfiguration Create()
    {
        var bases = new AudioStorageOptions
        {
            CuratedBasePath = @"F:\MUSIC",
            SecondaryBasePath = @"F:\MUSIC - LESS GOOD",
            StagingBasePath = @"F:\CD-RIP"
        };
        var sources = AudioGenreStorageCatalog.Scopes.SelectMany(scope => scope.Roots.Select(root =>
            new GenreConfigurationSource(new TrackGenre(scope.GenreFilter),
                new GenreSourceDraft(Path.Combine(bases.GetBasePath(root.Role), scope.FolderName), root.Role))));
        var intake = new GenreConfigurationSource(null,
            new GenreSourceDraft(Path.Combine(bases.StagingBasePath, "-incoming-"), AudioStorageRootRole.Staging));
        return new GenreConfiguration(AudioTierLabels.Default, BuiltInGenres.Definitions,
            GenreNavigationLayout.CreateDefault(BuiltInGenres.Definitions), sources.Append(intake).ToArray(), UseDefaultLayout: true);
    }
}
