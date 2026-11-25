using Cadenza.Application.Filesystem;
using Cadenza.Presentation.ViewModels;
using System.Globalization;

namespace Cadenza.Presentation.Services;

// Carries the view, scope, search, and request validity used to publish rows safely.
public sealed record LibraryRowsLoadRequest(
    LibraryViewOption View,
    string SearchText,
    Func<bool> IsCurrentRequest,
    CancellationToken CancellationToken = default,
    LibraryDataScope DataScope = LibraryDataScope.All,
    bool PreserveExistingRows = false,
    CultureInfo? MusicIndexOrderCulture = null);
