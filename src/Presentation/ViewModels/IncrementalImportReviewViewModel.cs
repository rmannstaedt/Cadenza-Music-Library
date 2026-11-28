using System.IO;
using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Presents the prepared incremental changes and collects explicit legacy identity resolutions during review.
public sealed class IncrementalImportReviewViewModel : ObservableObject
{
    private readonly int appliedCount;
    private IncrementalImportReviewRow? selectedChange;

    // Builds the review rows and continuation state from the prepared approval.
    public IncrementalImportReviewViewModel(CadenzaIncrementalImportApproval preview, bool allowLegacyReview)
    {
        var summary = preview.Summary;
        appliedCount = summary.AppliedCount;
        Summary = $"Discs  {summary.AddedDiscCount} added, {summary.UpdatedDiscCount} updated, {summary.SkippedDiscCount} skipped\n"
            + $"Tracks  {summary.AddedTrackCount} added, {summary.UpdatedTrackCount} updated, {summary.SkippedTrackCount} skipped";
        if (summary.AddedGenreCount > 0)
        {
            Summary += $"\nGenres  {summary.AddedGenreCount} added";
        }
        Rows = preview.Changes.Select(change => new IncrementalImportReviewRow(change, allowLegacyReview)).ToArray();
        selectedChange = Rows.FirstOrDefault(row => row.Change.FieldChanges.Count > 0 || row.Change.InventoryEffects.Count > 0)
            ?? Rows.FirstOrDefault();
        CanReviewLegacyMatches = Rows.Any(row => row.CanConfirmMatch);
        foreach (var row in Rows.Where(row => row.CanConfirmMatch))
        {
            row.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(ContinueLabel));
                OnPropertyChanged(nameof(CanContinue));
            };
        }
    }

    public string Summary { get; }
    public IReadOnlyList<IncrementalImportReviewRow> Rows { get; }
    public IncrementalImportReviewRow? SelectedChange
    {
        get => selectedChange;
        set
        {
            if (SetProperty(ref selectedChange, value))
            {
                OnPropertyChanged(nameof(SelectedDetails));
            }
        }
    }

    public string SelectedDetails => SelectedChange?.DescribeDetails() ?? string.Empty;
    public bool CanReviewLegacyMatches { get; }
    public bool CanContinue => appliedCount > 0 || Rows.Any(row => row.IsMatchConfirmed);
    public string ContinueLabel => Rows.Any(row => row.IsMatchConfirmed) ? "Review confirmed matches" : "Apply changes";

    // Returns only the legacy matches the user was allowed to confirm and explicitly selected.
    public IReadOnlyList<CadenzaLegacyImportMatch> GetConfirmedMatches() => Rows
        .Where(row => row.IsMatchConfirmed && row.CanConfirmMatch)
        .Select(row => row.Change.LegacyMatch!)
        .ToArray();
}

// Keeps per-change details and optional legacy match confirmation state for one review row.
public sealed class IncrementalImportReviewRow(CadenzaIncrementalImportChange change, bool allowLegacyReview)
    : ObservableObject
{
    private bool isMatchConfirmed;

    public CadenzaIncrementalImportChange Change { get; } = change;
    public int? DiscIndex => Change.DiscIndex > 0 ? Change.DiscIndex : null;
    public string Action => Change.Action switch
    {
        CadenzaIncrementalImportChangeKind.ManualReview => "Needs review",
        CadenzaIncrementalImportChangeKind.RepairIssue => "Repair issue",
        _ => Change.Action.ToString()
    };
    public bool CanConfirmMatch => allowLegacyReview && Change.LegacyMatch is not null;
    public bool IsMatchConfirmed
    {
        get => isMatchConfirmed;
        set => SetProperty(ref isMatchConfirmed, value && CanConfirmMatch);
    }

    // Formats catalog fields and inventory effects into the selected row's detailed review.
    public string DescribeDetails()
    {
        var sections = new List<string> { Change.Description };
        sections.AddRange(Change.FieldChanges.Select(DescribeField));
        foreach (var effect in Change.InventoryEffects)
        {
            sections.Add(string.Join(Environment.NewLine,
                $"{effect.Action} {Path.Join(effect.RootPath, effect.RelativeFolderPath, effect.RelativeFilePath)}",
                $"Storage root {effect.RootKey}",
                $"Current status {effect.PreviousStatus ?? "(no observation)"}",
                $"Proposed status {effect.ProposedStatus}"));
            sections.AddRange(effect.FieldChanges.Select(DescribeField));
        }
        return string.Join(Environment.NewLine + Environment.NewLine, sections);
    }

    private static string DescribeField(CadenzaIncrementalFieldChange field) => string.Join(Environment.NewLine,
        field.Field, "Current value", DisplayValue(field.PreviousValue), "Proposed value", DisplayValue(field.ProposedValue));

    private static string DisplayValue(string? value) => value switch
    {
        null => "(no value)",
        "" => "(blank)",
        _ => value
    };
}
