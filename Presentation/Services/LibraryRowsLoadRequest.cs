using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed record LibraryRowsLoadRequest(
    LibraryViewOption View,
    string SearchText,
    Func<bool> IsCurrentRequest,
    CancellationToken CancellationToken = default);
