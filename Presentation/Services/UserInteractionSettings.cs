namespace MusicLibrary.Presentation.Services;

public enum CatalogRowDoubleClickAction
{
    OpenInEditor,
    PlayDisc
}

public enum MediaKeyHandlingMode
{
    Standard,
    Alternate
}

public static class UserInteractionSettings
{
    public static CatalogRowDoubleClickAction ResolveDoubleClickAction(StoredUiState? state)
    {
        return TryResolveDefinedValue(
            state?.DoubleClickAction,
            CatalogRowDoubleClickAction.PlayDisc);
    }

    public static MediaKeyHandlingMode ResolveMediaKeyHandling(StoredUiState? state)
    {
        return TryResolveDefinedValue(
            state?.MediaKeyHandling,
            MediaKeyHandlingMode.Standard);
    }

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
