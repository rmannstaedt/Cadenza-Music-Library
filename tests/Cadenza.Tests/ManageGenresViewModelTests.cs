using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.ViewModels;
using FluentAssertions;

namespace Cadenza.Tests;

// Exercises draft, review, and commit behavior without changing desktop focus.
public sealed class ManageGenresViewModelTests
{
    [Fact]
    public void Layout_draft_moves_across_genre_types_and_applies_only_the_remaining_spacers()
    {
        var catalog = GenreCatalogSnapshot.Default;
        IReadOnlyList<GenreNavigationEntry>? applied = null;
        var editor = new GenreLayoutViewModel(catalog, (expected, desired) =>
        {
            expected.Should().Equal(catalog.NavigationLayout);
            applied = desired;
            return Task.FromResult(catalog.WithNavigation(desired));
        });
        var modern = editor.Items.Single(item => item.Entry.GenreKey == TrackGenre.Modern.Key);
        editor.Move(modern, editor.Items[0], after: false);
        editor.Items[0].Should().Be(modern);
        editor.AddSpacerCommand.Execute(null);
        var added = editor.SelectedItem!;
        editor.MoveUpCommand.Execute(null);
        editor.Items[0].Should().Be(added);
        editor.SelectedItem = editor.Items.Last(item => item.Entry.SpacerId is not null);
        editor.RemoveSpacerCommand.Execute(null);
        applied.Should().BeNull();

        editor.ApplyCommand.Execute(null);
        applied.Should().StartWith(new[] { added.Entry, modern.Entry });
        applied!.Count(entry => entry.SpacerId is not null).Should().Be(1);
    }

    [Fact]
    public void Source_summary_and_edit_choices_use_the_catalog_label_with_the_saved_role()
    {
        var labels = AudioTierLabels.Default with { Secondary = "SECONDARY" };
        var catalog = new GenreCatalogSnapshot(GenreCatalogSnapshot.Default.Definitions, labels);
        var root = new AudioStorageRoot("baroque", "2nd SORT", @"D:\Audio\Baroque", AudioStorageRootRole.Secondary, 1,
            LastFailedScanUtc: DateTime.UtcNow)
        {
            GenreKey = TrackGenre.Baroque
        };
        var editor = new ManageGenresViewModel(catalog, [new(root, true)], _ => throw new NotSupportedException(),
            _ => throw new NotSupportedException());

        editor.SelectedGenre = catalog.FindActive(TrackGenre.Baroque);

        editor.SavedDetails.Should().NotContain(root.RootPath);
        editor.SavedSourceRows.Should().ContainSingle().Which.Should()
            .Be(new GenreSourceSummaryRow("SECONDARY", root.RootPath, true));
        editor.TierOptions.Should().Contain(new GenreTierOption(AudioStorageRootRole.Secondary, "SECONDARY"));
        editor.EditCommand.Execute(null);
        editor.SourceRows.Should().ContainSingle().Which.Tier.Should().Be(AudioStorageRootRole.Secondary);
    }

    [Fact]
    public void Tier_name_review_rejects_duplicate_and_reserved_names_and_applies_only_the_reviewed_change()
    {
        var saved = AudioTierLabels.Default;
        var applied = new List<AudioTierLabels>();
        var editor = new TierNamesViewModel(saved, (expected, proposal) =>
        {
            expected.Should().Be(saved);
            applied.Add(proposal);
            return Task.FromResult(new GenreCatalogSnapshot(GenreCatalogSnapshot.Default.Definitions, proposal));
        });

        editor.Secondary = " prime ";
        editor.ReviewCommand.Execute(null);
        editor.Error.Should().Contain("different name");
        editor.Secondary = "all";
        editor.ReviewCommand.Execute(null);
        editor.ApplyCommand.CanExecute(null).Should().BeFalse();
        applied.Should().BeEmpty();

        editor.Secondary = " SECONDARY ";
        editor.ReviewCommand.Execute(null);
        editor.ReviewRows.Should().ContainSingle().Which.Should().Be(new TierNameChange("2nd SORT", "SECONDARY"));
        editor.ApplyCommand.Execute(null);
        applied.Should().ContainSingle().Which.Should().Be(saved with { Secondary = "SECONDARY" });
    }

    [Fact]
    public void Folders_without_a_genre_review_and_reopen_without_changing_the_genre_list()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var saved = new AudioStorageRoot("intake", "NEW", @"F:\CD-RIP\-incoming-", AudioStorageRootRole.Staging, 2);
        var genre = new AudioStorageRoot("early", "PRIME", @"F:\Music\Baroque", AudioStorageRootRole.Curated, 0)
        {
            GenreKey = TrackGenre.Baroque
        };
        var installed = saved;
        var applied = 0;
        ManageGenresViewModel Open() => new(catalog, [new(installed, true), new(genre, true)],
            request => Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [], [installed], [genre]))), preview =>
            {
                preview.Request.Definition.Should().BeNull();
                installed = installed with { RootPath = preview.AddedSources.Single().Path };
                applied++;
                return Task.FromResult(catalog);
            });

        var editor = Open();
        editor.EditSourcesWithoutGenreCommand.Execute(null);
        editor.IsEditingGenre.Should().BeFalse();
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);
        editor.SourceRows[0].Path = @"F:\Unfiled";
        editor.ReviewCommand.Execute(null);
        editor.ReviewDetails.Should().Contain(line => line.Contains(@"F:\Unfiled"));
        editor.CancelDraftCommand.Execute(null);
        applied.Should().Be(0);

        editor = Open();
        editor.EditSourcesWithoutGenreCommand.Execute(null);
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);
        editor.SourceRows[0].Path = @"F:\Unfiled";
        editor.ReviewCommand.Execute(null);
        editor.ApplyCommand.Execute(null);
        applied.Should().Be(1);

        editor = Open();
        editor.EditSourcesWithoutGenreCommand.Execute(null);
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(@"F:\Unfiled");
        editor.Genres.Should().HaveCount(catalog.Active.Count);
        editor.CancelDraftCommand.Execute(null);
        editor.SelectedGenre = catalog.FindActive(TrackGenre.Baroque);
        editor.EditCommand.Execute(null);
        editor.SourceRows.Should().ContainSingle().Which.Path.Should().Be(genre.RootPath);
    }

    [Fact]
    public void Invalid_draft_and_cancelled_review_leave_the_original_genre_and_sources_in_place()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var baroque = catalog.FindActive(TrackGenre.Baroque)!;
        var saved = new AudioStorageRoot("old", "PRIME", @"C:\Audio\Early", AudioStorageRootRole.Curated, 0)
        {
            GenreKey = baroque.Key
        };
        var other = new AudioStorageRoot("other", "2nd SORT", @"D:\Audio\Existing", AudioStorageRootRole.Secondary, 1)
        {
            GenreKey = TrackGenre.Classical
        };
        var commits = 0;
        var viewModel = new ManageGenresViewModel(catalog, [new(saved, true), new(other, true)],
            request => Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [], [saved], [other]))
                with { SourceAvailability = new GenreSourceAvailabilityCheck(DateTime.UtcNow,
                    new HashSet<string> { other.RootPath }) }),
            _ => { commits++; return Task.FromResult(catalog); });
        viewModel.SelectedGenre = baroque;
        viewModel.EditCommand.Execute(null);
        viewModel.Name = "Early works";
        viewModel.AddSourceCommand.Execute(null);
        viewModel.SourceRows[1].Path = saved.RootPath;
        viewModel.ReviewCommand.Execute(null);
        viewModel.Error.Should().Contain("distinct");
        viewModel.IsEditing.Should().BeTrue();
        viewModel.ApplyCommand.CanExecute(null).Should().BeFalse();

        viewModel.SourceRows[1].Path = other.RootPath;
        viewModel.ReviewCommand.Execute(null);
        viewModel.IsReviewing.Should().BeTrue();
        viewModel.ReviewDetails.Should().Contain(line => line.Contains("Deactivate 2nd SORT") && line.Contains("Classical"));
        viewModel.ReviewDetails.Should().Contain(line => line.Contains("Add PRIME") && line.Contains("currently unavailable"));
        viewModel.BackCommand.Execute(null);
        viewModel.Name.Should().Be("Early works");
        viewModel.CancelDraftCommand.Execute(null);
        viewModel.IsBrowsing.Should().BeTrue();
        commits.Should().Be(0);
        viewModel.CommittedCatalog.Should().BeNull();

        viewModel.EditCommand.Execute(null);
        viewModel.Name.Should().Be(baroque.Name);
        viewModel.SourceRows.Should().ContainSingle().Which.Path.Should().Be(saved.RootPath);
    }

    [Fact]
    public void Delete_requires_a_destination_and_applies_exactly_the_reviewed_request()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var genre = catalog.FindActive(TrackGenre.Baroque)!;
        var remaining = new GenreCatalogSnapshot(catalog.Definitions.Select(definition =>
            definition.Key == genre.Key ? definition with { IsRetired = true } : definition));
        var track = new GenreChangeTrack(13, 4, DateTime.UtcNow, string.Empty, null);
        GenreChangePreview? reviewed = null;
        GenreChangePreview? applied = null;
        var viewModel = new ManageGenresViewModel(catalog, [],
            request => Task.FromResult(reviewed = GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [track], [], []))),
            preview =>
            {
                applied = preview;
                return Task.FromResult(remaining);
            });
        var completed = 0;
        viewModel.ChangeCommitted += (_, _) => completed++;
        viewModel.SelectedGenre = genre;
        viewModel.DeleteCommand.Execute(null);
        viewModel.DeleteDestination.Should().BeNull();
        viewModel.ReviewCommand.CanExecute(null).Should().BeFalse();
        viewModel.DeleteDestinations.Should().NotContain(destination => destination.Key == genre.Key);

        viewModel.DeleteDestination = viewModel.DeleteDestinations.Single(destination => destination.Key == TrackGenre.Unassigned);
        viewModel.ReviewCommand.Execute(null);
        viewModel.ReviewDetails.Should().Contain(line => line.Contains("1 track across 1 disc") && line.Contains("Unassigned"));
        applied.Should().BeNull();
        viewModel.ApplyCommand.Execute(null);

        applied.Should().BeSameAs(reviewed);
        applied!.Request.ReassignTo.Should().Be(TrackGenre.Unassigned);
        viewModel.CommittedCatalog.Should().BeSameAs(remaining);
        completed.Should().Be(1);
    }

    [Fact]
    public void An_expired_review_stays_open_without_reporting_a_commit()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var viewModel = new ManageGenresViewModel(catalog, [],
            request => Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                new GenreChangeState(catalog, [], [], []))),
            _ => Task.FromException<GenreCatalogSnapshot>(new InvalidOperationException("The affected tracks changed. Review again.")));
        viewModel.AddCommand.Execute(null);
        viewModel.Name = "Blues";
        viewModel.ReviewCommand.Execute(null);
        viewModel.ApplyCommand.Execute(null);

        viewModel.Error.Should().Contain("Review again");
        viewModel.IsReviewing.Should().BeTrue();
        viewModel.CommittedCatalog.Should().BeNull();
        viewModel.BackCommand.Execute(null);
        viewModel.Name.Should().Be("Blues");
    }
}
