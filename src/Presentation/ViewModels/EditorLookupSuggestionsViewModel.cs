using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Owns field-specific suggestions so typing in one editor control leaves other fields and saved values intact.
public sealed class EditorLookupSuggestionsViewModel : ObservableObject
{
    private readonly IReadOnlyCollection<string> discQualities;
    private readonly IReadOnlyCollection<string> fileSampleRates;
    private readonly IReadOnlyCollection<string> fileBitDepths;
    private readonly IReadOnlyCollection<string> fileCodecs;
    private readonly IReadOnlyCollection<string> fileBitRates;
    private IReadOnlyCollection<EditorLookupValue> composerLookupValues = [];
    private IReadOnlyCollection<string> conductorLookupValues = [];
    private IReadOnlyCollection<string> orchestraLookupValues = [];
    private IReadOnlyCollection<string> performerLookupValues = [];
    private IReadOnlyCollection<string> labelLookupValues = [];
    private IReadOnlyCollection<EditorLookupValue> filedUnderSuggestions = [];
    private IReadOnlyCollection<EditorLookupValue> composerSuggestions = [];
    private IReadOnlyCollection<string> labelSuggestions = [];
    private IReadOnlyCollection<string> soundQualitySuggestions = [];
    private IReadOnlyCollection<string> fileSampleRateSuggestions = [];
    private IReadOnlyCollection<string> fileBitDepthSuggestions = [];
    private IReadOnlyCollection<string> fileCodecSuggestions = [];
    private IReadOnlyCollection<string> fileBitRateSuggestions = [];
    private IReadOnlyCollection<string> conductorSuggestions = [];
    private IReadOnlyCollection<string> orchestraSuggestions = [];

    // Captures the accepted fixed values used alongside the catalog-backed suggestions.
    public EditorLookupSuggestionsViewModel(
        IReadOnlyCollection<string> discQualities,
        IReadOnlyCollection<string> fileSampleRates,
        IReadOnlyCollection<string> fileBitDepths,
        IReadOnlyCollection<string> fileCodecs,
        IReadOnlyCollection<string> fileBitRates)
    {
        this.discQualities = discQualities;
        this.fileSampleRates = fileSampleRates;
        this.fileBitDepths = fileBitDepths;
        this.fileCodecs = fileCodecs;
        this.fileBitRates = fileBitRates;
        ResetStaticSuggestions();
        ResetLoadedSuggestions();
    }

    public IReadOnlyCollection<EditorLookupValue> ComposerLookupValues => composerLookupValues;
    public IReadOnlyCollection<string> ConductorLookupValues => conductorLookupValues;
    public IReadOnlyCollection<string> OrchestraLookupValues => orchestraLookupValues;
    public IReadOnlyCollection<string> PerformerLookupValues => performerLookupValues;
    public IReadOnlyCollection<string> LabelLookupValues => labelLookupValues;
    public IReadOnlyCollection<EditorLookupValue> FiledUnderSuggestions => filedUnderSuggestions;
    public IReadOnlyCollection<EditorLookupValue> ComposerSuggestions => composerSuggestions;
    public IReadOnlyCollection<string> LabelSuggestions => labelSuggestions;
    public IReadOnlyCollection<string> SoundQualitySuggestions => soundQualitySuggestions;
    public IReadOnlyCollection<string> FileSampleRateSuggestions => fileSampleRateSuggestions;
    public IReadOnlyCollection<string> FileBitDepthSuggestions => fileBitDepthSuggestions;
    public IReadOnlyCollection<string> FileCodecSuggestions => fileCodecSuggestions;
    public IReadOnlyCollection<string> FileBitRateSuggestions => fileBitRateSuggestions;
    public IReadOnlyCollection<string> ConductorSuggestions => conductorSuggestions;
    public IReadOnlyCollection<string> OrchestraSuggestions => orchestraSuggestions;

    // Formats catalog lookup values and republishes the initial suggestions for the current draft.
    public void Load(EditorLookupModel lookups)
    {
        composerLookupValues = lookups.Composers
            .Select(composer => new EditorLookupValue(composer, FormatComposerListValue(composer)))
            .OrderBy(composer => composer.ListValue, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        conductorLookupValues = lookups.Conductors.ToArray();
        orchestraLookupValues = lookups.Orchestras.ToArray();
        performerLookupValues = lookups.Performers.ToArray();
        labelLookupValues = lookups.Labels.ToArray();
        NotifyLoadedValuesChanged();
        ResetLoadedSuggestions();
    }

    // Clears suggestions sourced from a prior catalog or editor context.
    public void ClearLoadedValues()
    {
        composerLookupValues = [];
        conductorLookupValues = [];
        orchestraLookupValues = [];
        performerLookupValues = [];
        labelLookupValues = [];
        NotifyLoadedValuesChanged();
        ResetLoadedSuggestions();
    }

    // Filters only the selected field and returns its match count to the control.
    public int Update(EditorLookupField field, string typedText)
    {
        return field switch
        {
            EditorLookupField.FiledUnder => Set(ref filedUnderSuggestions,
                EditorLookupTypeAhead.FindMatches(composerLookupValues, typedText), nameof(FiledUnderSuggestions)),
            EditorLookupField.Label => Set(ref labelSuggestions,
                EditorLookupTypeAhead.FindMatches(labelLookupValues, typedText), nameof(LabelSuggestions)),
            EditorLookupField.SoundQuality => Set(ref soundQualitySuggestions,
                EditorLookupTypeAhead.FindMatches(discQualities, typedText), nameof(SoundQualitySuggestions)),
            EditorLookupField.FileSampleRate => Set(ref fileSampleRateSuggestions,
                EditorLookupTypeAhead.FindMatches(fileSampleRates, typedText), nameof(FileSampleRateSuggestions)),
            EditorLookupField.FileBitDepth => Set(ref fileBitDepthSuggestions,
                EditorLookupTypeAhead.FindMatches(fileBitDepths, typedText), nameof(FileBitDepthSuggestions)),
            EditorLookupField.FileCodec => Set(ref fileCodecSuggestions,
                EditorLookupTypeAhead.FindMatches(fileCodecs, typedText), nameof(FileCodecSuggestions)),
            EditorLookupField.FileBitRate => Set(ref fileBitRateSuggestions,
                EditorLookupTypeAhead.FindMatches(fileBitRates, typedText), nameof(FileBitRateSuggestions)),
            EditorLookupField.Composer => Set(ref composerSuggestions,
                EditorLookupTypeAhead.FindMatches(composerLookupValues, typedText), nameof(ComposerSuggestions)),
            EditorLookupField.Conductor => Set(ref conductorSuggestions,
                EditorLookupTypeAhead.FindMatches(conductorLookupValues, typedText), nameof(ConductorSuggestions)),
            EditorLookupField.Orchestra => Set(ref orchestraSuggestions,
                EditorLookupTypeAhead.FindMatches(orchestraLookupValues, typedText), nameof(OrchestraSuggestions)),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
        };
    }

    // Clears the selected field's typed filter and restores its unfiltered choices.
    public void Reset(EditorLookupField field) => Update(field, string.Empty);

    private int Set<T>(ref IReadOnlyCollection<T> target, IReadOnlyCollection<T> value, string propertyName)
    {
        target = value;
        OnPropertyChanged(propertyName);
        return value.Count;
    }

    private void ResetStaticSuggestions()
    {
        Reset(EditorLookupField.SoundQuality);
        Reset(EditorLookupField.FileSampleRate);
        Reset(EditorLookupField.FileBitDepth);
        Reset(EditorLookupField.FileCodec);
        Reset(EditorLookupField.FileBitRate);
    }

    private void ResetLoadedSuggestions()
    {
        Reset(EditorLookupField.FiledUnder);
        Reset(EditorLookupField.Composer);
        Reset(EditorLookupField.Label);
        Reset(EditorLookupField.Conductor);
        Reset(EditorLookupField.Orchestra);
    }

    private void NotifyLoadedValuesChanged()
    {
        OnPropertyChanged(nameof(ComposerLookupValues));
        OnPropertyChanged(nameof(ConductorLookupValues));
        OnPropertyChanged(nameof(OrchestraLookupValues));
        OnPropertyChanged(nameof(PerformerLookupValues));
        OnPropertyChanged(nameof(LabelLookupValues));
    }

    private static string FormatComposerListValue(string composer)
    {
        var trimmedComposer = composer.Trim();
        if ((trimmedComposer.StartsWith('<') && trimmedComposer.EndsWith('>'))
            || trimmedComposer.Contains(',', StringComparison.Ordinal))
        {
            return trimmedComposer;
        }

        var parts = trimmedComposer.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length < 2
            ? trimmedComposer
            : $"{parts[^1]}, {string.Join(' ', parts.Take(parts.Length - 1))}";
    }
}
