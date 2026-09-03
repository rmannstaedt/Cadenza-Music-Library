using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed record LibraryRowsLoadRequest(
    LibraryViewOption View,
    string SearchText,
    Func<bool> IsCurrentRequest,
    CancellationToken CancellationToken = default,
    LibraryDataScope DataScope = LibraryDataScope.All,
    bool PreserveExistingRows = false);
