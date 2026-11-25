namespace Cadenza.Presentation.Services;

// Stores the user's normal catalog-row double-click action independently of Folder Tree behavior.
public enum CatalogRowDoubleClickAction
{
    OpenInEditor,
    PlayDisc
}

// Selects standard media-key routing or the native-only compatibility mode.
public enum MediaKeyHandlingMode
{
    Standard,
    Alternate
}

// Parses and stores stable interaction settings for the main window.
public static class UserInteractionSettings
{
    // Uses the saved catalog-row action or the original Play disc behavior for an unset value.
    public static CatalogRowDoubleClickAction ResolveDoubleClickAction(StoredUiState? state)
    {
        return TryResolveDefinedValue(
            state?.DoubleClickAction,
            CatalogRowDoubleClickAction.PlayDisc);
    }

    // Uses the saved media-key mode or standard routing for a new profile.
    public static MediaKeyHandlingMode ResolveMediaKeyHandling(StoredUiState? state)
    {
        return TryResolveDefinedValue(
            state?.MediaKeyHandling,
            MediaKeyHandlingMode.Standard);
    }

    // Persists both interaction choices using their stable names.
    public static void Store(
        StoredUiState state,
        CatalogRowDoubleClickAction doubleClickAction,
        MediaKeyHandlingMode mediaKeyHandling)
    {
        ArgumentNullException.ThrowIfNull(state);

        state.DoubleClickAction = doubleClickAction.ToString();
        state.MediaKeyHandling = mediaKeyHandling.ToString();
    }

    private static TEnum TryResolveDefinedValue<TEnum>(string? storedValue, TEnum fallback)
        where TEnum : struct, Enum
    {
        return storedValue is not null
            && Enum.GetNames<TEnum>().Contains(storedValue, StringComparer.OrdinalIgnoreCase)
            && Enum.TryParse<TEnum>(
                storedValue,
                ignoreCase: true,
                out var value)
                ? value
                : fallback;
    }
}
