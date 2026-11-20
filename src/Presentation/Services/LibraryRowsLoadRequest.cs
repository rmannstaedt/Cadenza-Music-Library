using Cadenza.Application.Filesystem;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Presentation.Services;

public sealed record LibraryRowsLoadRequest(
    LibraryViewOption View,
    string SearchText,
    Func<bool> IsCurrentRequest,
    CancellationToken CancellationToken = default,
    LibraryDataScope DataScope = LibraryDataScope.All,
    bool PreserveExistingRows = false);
