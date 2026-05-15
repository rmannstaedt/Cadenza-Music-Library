using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Presentation.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class EditorSelectionChangeRuleTests
{
    [Fact]
    public async Task Search_does_not_prompt_for_unsaved_editor_changes()
    {
        var fixture = await CreateFixtureAsync();
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SearchText = "beethoven";
        await WaitUntilAsync(() => fixture.ViewModel.Browser.LibraryRows.Any(row => row.DiscTitle.Contains("Beethoven")));

        fixture.Prompt.RequestCount.Should().Be(0);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task Search_navigation_that_changes_disc_prompts_for_unsaved_editor_changes_after_resolving_result_row()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Cancel);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SearchText = "beethoven";
        await WaitUntilAsync(() => fixture.ViewModel.Browser.LibraryRows.Any(row => row.DiscTitle.Contains("Beethoven")));
        fixture.Prompt.RequestCount.Should().Be(0);

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.DiscId == fixture.FirstRow.DiscId);

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task Selection_change_discard_loads_new_selected_disc()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Discard);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Beethoven Symphonies");

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().BeEmpty();
        fixture.ViewModel.Browser.SelectedRow!.DiscId.Should().Be(fixture.SecondRow.DiscId);
    }

    [Fact]
    public async Task Selection_change_cancel_restores_previous_selection_and_editor_contents()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Cancel);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.DiscId == fixture.FirstRow.DiscId);

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task Selection_change_save_failure_restores_previous_selection_and_keeps_current_editor()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.EditingService.ThrowOnSave = new MusicLibraryValidationException(new[] { "Track 1 title is required." });
        fixture.ViewModel.Editor.SelectedTrack!.Title = "";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.DiscId == fixture.FirstRow.DiscId);

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("");
    }

    [Fact]
    public async Task Selection_change_save_success_persists_changes_and_loads_new_selected_disc()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Saved Change";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Beethoven Symphonies");

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().ContainSingle()
            .Which.Title.Should().Be("Saved Change");
        fixture.ViewModel.Browser.SelectedRow!.DiscId.Should().Be(fixture.SecondRow.DiscId);
    }

    [Fact]
    public async Task External_editor_close_cancel_keeps_editor_open_with_unsaved_changes()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Cancel);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeFalse();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.IsEditorOpen.Should().BeTrue();
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task External_editor_close_discard_allows_close_without_saving()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Discard);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeTrue();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().BeEmpty();
    }

    [Fact]
    public async Task External_editor_close_save_persists_changes_before_allowing_close()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Saved Change";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeTrue();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().ContainSingle()
            .Which.Title.Should().Be("Saved Change");
    }

    [Fact]
    public async Task External_editor_close_save_failure_keeps_editor_open()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.EditingService.ThrowOnSave = new MusicLibraryValidationException(new[] { "Track 1 title is required." });
        fixture.ViewModel.Editor.SelectedTrack!.Title = "";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeFalse();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.IsEditorOpen.Should().BeTrue();
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("");
    }

    private static async Task<Fixture> CreateFixtureAsync(
        EditorSelectionChangeChoice promptChoice = EditorSelectionChangeChoice.Cancel)
    {
        var firstRow = Row(10, 100, "Bela Bartok", "Concerto for Orchestra");
        var secondRow = Row(20, 200, "Beethoven Symphonies", "Symphony No. 5");
        var queryService = new FakeQueryService(new[] { firstRow, secondRow });
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(10, 100, 1000, "Bela Bartok", "Concerto for Orchestra");
        editingService.Discs[20] = CreateDisc(20, 200, 2000, "Beethoven Symphonies", "Symphony No. 5");
        var prompt = new FakePrompt(promptChoice);
        var viewModel = new MainWindowViewModel(
            queryService,
            editingService,
            new FakeUserSettingsStore(),
            prompt);

        await viewModel.InitializeAsync();

        return new Fixture(viewModel, editingService, prompt, firstRow, secondRow);
    }

    private sealed record Fixture(
        MainWindowViewModel ViewModel,
        FakeEditingService EditingService,
        FakePrompt Prompt,
        LibraryViewRow FirstRow,
        LibraryViewRow SecondRow)
    {
        public async Task OpenEditorForFirstRowAsync()
        {
            ViewModel.Browser.SelectedRow = FirstRow;
            ViewModel.Editor.EditSelectionCommand.Execute(null);
            await WaitUntilAsync(() => ViewModel.Editor.SelectedDisc is not null);
        }
    }

    private static LibraryViewRow Row(int discId, int discIndex, string discTitle, string trackTitle)
    {
        return new LibraryViewRow(
            discId,
            discId * 10,
            discIndex,
            discTitle,
            "Category",
            null,
            trackTitle,
            null,
            null,
            null,
            null,
            "baroque");
    }

    private static DiscEditorModel CreateDisc(
        int id,
        int discIndex,
        int trackId,
        string discTitle,
        string trackTitle)
    {
        var disc = new DiscEditorModel
        {
            Id = id,
            DiscIndex = discIndex,
            Title = discTitle,
            Label = "Label"
        };
        disc.Tracks.Add(new TrackEditorModel
        {
            Id = trackId,
            DiscId = id,
            Genre = "Baroque",
            Title = trackTitle,
            Composer = "Composer"
        });
        return disc;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        while (!condition())
        {
            cancellationTokenSource.Token.ThrowIfCancellationRequested();
            await Task.Delay(10, cancellationTokenSource.Token);
        }
    }

    private sealed class FakePrompt : IEditorSelectionChangePrompt
    {
        private readonly EditorSelectionChangeChoice choice;

        public FakePrompt(EditorSelectionChangeChoice choice)
        {
            this.choice = choice;
        }

        public int RequestCount { get; private set; }

        public Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync()
        {
            RequestCount++;
            return Task.FromResult(choice);
        }
    }

    private sealed class FakeQueryService : IMusicLibraryQueryService
    {
        private readonly IReadOnlyList<LibraryViewRow> rows;

        public FakeQueryService(IReadOnlyList<LibraryViewRow> rows)
        {
            this.rows = rows;
        }

        public Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<DiscSummary>>(Array.Empty<DiscSummary>());
        }

        public Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<LibraryViewRow>>(FilterRows(searchText).ToArray());
        }

        public Task<IReadOnlyCollection<LibraryViewRow>> SearchPreviewRowsAsync(
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            int discCount,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<LibraryViewRow>>(rows.Take(discCount).ToArray());
        }

        public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var row in FilterRows(searchText))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
                await Task.Yield();
            }
        }

        public Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public void InvalidateCatalog()
        {
        }

        private IEnumerable<LibraryViewRow> FilterRows(string? searchText)
        {
            return string.IsNullOrWhiteSpace(searchText)
                ? rows
                : rows.Where(row => row.DiscTitle.Contains(searchText, StringComparison.OrdinalIgnoreCase)
                    || row.Title.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }
    }

    private sealed class FakeEditingService : IMusicLibraryEditingService
    {
        public Dictionary<int, DiscEditorModel> Discs { get; } = new();

        public List<TrackEditorModel> UpdatedTracks { get; } = new();

        public Exception? ThrowOnSave { get; set; }

        public Task<DiscEditorModel?> GetDiscForEditingAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Discs.TryGetValue(discId, out var disc) ? Clone(disc) : null);
        }

        public Task<EditorLookupModel> GetEditorLookupsAsync(
            string? genre,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new EditorLookupModel(
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>()));
        }

        public Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
            DiscEditorModel disc,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SavedTrackIdentity(disc.Id, disc.Tracks.First().Id));
        }

        public Task<SavedTrackIdentity> AddTrackAsync(
            int discId,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SavedTrackIdentity(discId, track.Id));
        }

        public Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
            DiscEditorModel disc,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SavedTrackIdentity(disc.Id, track.Id));
        }

        public Task<SavedTrackIdentity> UpdateTrackAsync(
            int discId,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            UpdatedTracks.Add(track);
            return Task.FromResult(new SavedTrackIdentity(discId, track.Id));
        }

        public Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
            DiscEditorModel disc,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            UpdatedTracks.Add(track);
            return Task.FromResult(new SavedTrackIdentity(disc.Id, track.Id));
        }

        private static DiscEditorModel Clone(DiscEditorModel source)
        {
            var result = new DiscEditorModel
            {
                Id = source.Id,
                DiscIndex = source.DiscIndex,
                Title = source.Title,
                Label = source.Label,
                Quality = source.Quality,
                NotesMarkdown = source.NotesMarkdown
            };

            foreach (var track in source.Tracks)
            {
                result.Tracks.Add(new TrackEditorModel
                {
                    Id = track.Id,
                    DiscId = track.DiscId,
                    Genre = track.Genre,
                    Composer = track.Composer,
                    Opus = track.Opus,
                    Title = track.Title,
                    Conductor = track.Conductor,
                    Orchestra = track.Orchestra,
                    FiledUnder = track.FiledUnder,
                    PerformedBy = track.PerformedBy,
                    NotesMarkdown = track.NotesMarkdown
                });
            }

            return result;
        }
    }

    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        private Dictionary<string, Dictionary<string, DataGridLength>> columnWidths = new();

        public StoredUiState? State { get; private set; }

        public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
        {
            return columnWidths;
        }

        public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
        {
            this.columnWidths = columnWidths;
        }

        public StoredUiState? LoadUiState()
        {
            return State;
        }

        public void SaveUiState(StoredUiState state)
        {
            State = state;
        }
    }
}
