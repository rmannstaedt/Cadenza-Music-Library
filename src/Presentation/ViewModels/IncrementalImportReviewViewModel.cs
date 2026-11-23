using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

public sealed class IncrementalImportReviewViewModel : ObservableObject
{
    private readonly int appliedCount;

    public IncrementalImportReviewViewModel(CadenzaIncrementalImportApproval preview, bool allowLegacyReview)
    {
        var summary = preview.Summary;
        appliedCount = summary.AppliedCount;
        Summary = $"Discs  {summary.AddedDiscCount} added, {summary.UpdatedDiscCount} updated, {summary.SkippedDiscCount} skipped\n"
            + $"Tracks  {summary.AddedTrackCount} added, {summary.UpdatedTrackCount} updated, {summary.SkippedTrackCount} skipped";
        Rows = preview.Changes.Select(change => new IncrementalImportReviewRow(change, allowLegacyReview)).ToArray();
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
    public bool CanReviewLegacyMatches { get; }
    public bool CanContinue => appliedCount > 0 || Rows.Any(row => row.IsMatchConfirmed);
    public string ContinueLabel => Rows.Any(row => row.IsMatchConfirmed) ? "Review confirmed matches" : "Apply changes";

    public IReadOnlyList<CadenzaLegacyImportMatch> GetConfirmedMatches() => Rows
        .Where(row => row.IsMatchConfirmed && row.CanConfirmMatch)
        .Select(row => row.Change.LegacyMatch!)
        .ToArray();
}

public sealed class IncrementalImportReviewRow(CadenzaIncrementalImportChange change, bool allowLegacyReview)
    : ObservableObject
{
    private bool isMatchConfirmed;

    public CadenzaIncrementalImportChange Change { get; } = change;
    public string Action => Change.Action == CadenzaIncrementalImportChangeKind.ManualReview
        ? "Needs review"
        : Change.Action.ToString();
    public bool CanConfirmMatch => allowLegacyReview && Change.LegacyMatch is not null;
    public bool IsMatchConfirmed
    {
        get => isMatchConfirmed;
        set => SetProperty(ref isMatchConfirmed, value && CanConfirmMatch);
    }
}
