namespace Cadenza.Application.Models;

// Selects the browse projection and grouping policy for a navigation view.
public enum LibraryViewMode
{
    AllDiscs = 0,
    ByGenre = 1,
    ByComposer = 2,
    ByPerformer = 3,
    ByDiscTitle = 4,
    ByMusicTitle = 5,
    ByComposerTitle = 6,
    ByConductor = 7,
    ByOrchestra = 8,
    ByInstrument = 9
}
