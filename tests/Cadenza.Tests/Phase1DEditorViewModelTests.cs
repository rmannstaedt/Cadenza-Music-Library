using FluentAssertions;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Exercises editor drafts, lookups, filepaths, selection edits, and the save and deletion lifecycle.
public sealed class Phase1DEditorViewModelTests
{
    [Fact]
    public async Task Editor_reads_filepaths_from_shared_snapshot_without_scanning_or_becoming_dirty()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000, title: "Selected Disc");
        var audio = CreateAudioLocationFixture();
        var workspace = CreateWorkspace(editingService, audioLocations: audio.Service);
        workspace.SelectRow(Row(10, 100, "Selected Disc", trackId: 1000));

        await workspace.OpenEditTrackForCurrentSelectionAsync();

        workspace.DiscFilePaths.Should().Be(@"F:\MUSIC\NEOCLASSICAL\Selected Disc #0100");
        workspace.FileLocationStatus.Should().Be("known");
        workspace.HasUnsavedChanges.Should().BeFalse();
        workspace.RefreshFilepathsCommand.CanExecute(null).Should().BeTrue();
        audio.ScanService.ScanCount.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_published_catalog_genre_rebases_an_open_editor_without_overwriting_user_input(bool editedGenre)
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000, title: "Selected Disc");
        var audio = CreateAudioLocationFixture();
        var workspace = CreateWorkspace(editingService, audioLocations: audio.Service);
        workspace.SelectRow(Row(10, 100, "Selected Disc", trackId: 1000));
        await workspace.OpenEditTrackForCurrentSelectionAsync();
        if (editedGenre)
        {
            workspace.SelectedTrack!.Genre = "Modern";
        }

        await audio.Snapshot.PublishGenreAsync("Classical");

        workspace.SelectedTrack!.Genre.Should().Be(editedGenre ? "Modern" : "Classical");
        workspace.HasUnsavedChanges.Should().Be(editedGenre);
    }

    [Fact]
    public async Task Editor_filepath_refresh_remains_disabled_until_startup_scan_is_terminal()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000, title: "Selected Disc");
        var startupScan = new MutableStartupScanService(
            AudioLocationStartupScanState.Running(54));
        var audio = CreateAudioLocationFixture(startupScan);
        var workspace = CreateWorkspace(editingService, audioLocations: audio.Service);
        workspace.SelectRow(Row(10, 100, "Selected Disc", trackId: 1000));

        await workspace.OpenEditTrackForCurrentSelectionAsync();

        workspace.RefreshFilepathsCommand.CanExecute(null).Should().BeFalse();
        var refresh = () => audio.Service.RefreshAsync(
            [new AudioCatalogDiscIdentity(10, 100)],
            rootKeys: null,
            AudioLocationScanScope.Selected,
            cancellationToken: TestContext.Current.CancellationToken);
        await refresh.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*startup scan*");
        audio.ScanService.ScanCount.Should().Be(0);

        startupScan.Publish(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Completed,
            54,
            54,
            null,
            [],
            [],
            null));

        workspace.RefreshFilepathsCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Editor_workspace_loads_selected_disc_only_when_row_selected()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Selected Disc");
        var workspace = CreateWorkspace(editingService);

        workspace.EditSelectionCommand.CanExecute(null).Should().BeFalse();
        workspace.EditSelectionCommand.Execute(null);

        workspace.IsEditorOpen.Should().BeFalse();
        workspace.SelectedDisc.Should().BeNull();
        editingService.LoadedDiscIds.Should().BeEmpty();

        workspace.SelectRow(Row(10, 100, "Selected Disc"));
        workspace.EditSelectionCommand.CanExecute(null).Should().BeTrue();
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.IsEditorOpen.Should().BeTrue();
        workspace.SelectedDisc!.Id.Should().Be(10);
        workspace.SelectedDisc.Title.Should().Be("Selected Disc");
        workspace.EditorStatusText.Should().Be("Editing track");
        workspace.IsEditorStatusWarning.Should().BeFalse();
        editingService.LoadedDiscIds.Should().Equal(10);
    }

    [Fact]
    public async Task Latest_genre_lookup_wins_when_an_older_request_completes_last()
    {
        var firstLookup = new TaskCompletionSource<EditorLookupModel>();
        var secondLookup = new TaskCompletionSource<EditorLookupModel>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var lookupTokens = new List<CancellationToken>();
        var editingService = new FakeEditingService
        {
            LoadLookupsAsync = (genre, cancellationToken) =>
            {
                lookupTokens.Add(cancellationToken);
                return genre == "Baroque" ? firstLookup.Task : secondLookup.Task;
            }
        };
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000);
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Selected Disc", trackId: 1000));

        await workspace.OpenEditTrackForCurrentSelectionAsync();
        await WaitUntilAsync(() => lookupTokens.Count == 1);
        workspace.SelectedTrack!.Genre = "Classical";
        await WaitUntilAsync(() => lookupTokens.Count == 2);

        lookupTokens[0].IsCancellationRequested.Should().BeTrue();
        secondLookup.SetResult(CreateLookups("Current Composer"));
        await WaitUntilAsync(() => workspace.ComposerLookupValues.Any(
            value => value.DisplayValue == "Current Composer"));
        firstLookup.SetResult(CreateLookups("Stale Composer"));

        workspace.ComposerLookupValues.Select(value => value.DisplayValue)
            .Should().Equal("Current Composer");
    }

    [Fact]
    public async Task Stale_lookup_failure_does_not_clear_current_suggestions()
    {
        var firstLookup = new TaskCompletionSource<EditorLookupModel>();
        var secondLookup = new TaskCompletionSource<EditorLookupModel>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var editingService = new FakeEditingService
        {
            LoadLookupsAsync = (genre, _) => genre == "Baroque" ? firstLookup.Task : secondLookup.Task
        };
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000);
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Selected Disc", trackId: 1000));

        await workspace.OpenEditTrackForCurrentSelectionAsync();
        workspace.SelectedTrack!.Genre = "Classical";
        secondLookup.SetResult(CreateLookups("Current Composer"));
        await WaitUntilAsync(() => workspace.ComposerLookupValues.Any(
            value => value.DisplayValue == "Current Composer"));
        firstLookup.SetException(new IOException("stale lookup failed"));

        workspace.ComposerLookupValues.Select(value => value.DisplayValue)
            .Should().Equal("Current Composer");
    }

    [Fact]
    public async Task Main_window_editor_launch_commands_are_disabled_while_editor_is_open()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Selected Disc");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Selected Disc"));

        workspace.StartNewDiscCommand.CanExecute(null).Should().BeTrue();
        workspace.StartNewTrackCommand.CanExecute(null).Should().BeTrue();
        workspace.EditSelectionCommand.CanExecute(null).Should().BeTrue();

        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.IsEditorOpen);

        workspace.StartNewDiscCommand.CanExecute(null).Should().BeFalse();
        workspace.StartNewTrackCommand.CanExecute(null).Should().BeFalse();
        workspace.EditSelectionCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Main_window_editor_launch_commands_reenable_after_editor_closes()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Selected Disc");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Selected Disc"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.IsEditorOpen);

        workspace.CloseEditor();

        workspace.StartNewDiscCommand.CanExecute(null).Should().BeTrue();
        workspace.StartNewTrackCommand.CanExecute(null).Should().BeTrue();
        workspace.EditSelectionCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Editor_workspace_lists_required_track_genres_with_display_names()
    {
        var workspace = CreateWorkspace(new FakeEditingService());

        workspace.TrackGenres.Should().Equal(
            "Baroque",
            "Christmas",
            "Classical",
            "Classical Compilations",
            "Ethnic",
            "Folk",
            "Gregorian",
            "Heavy Metal",
            "Jazz & Neo",
            "Modern",
            "Modern Compilations",
            "Musical & Plays",
            "Neoclassical",
            "New Age",
            "Russian",
            "Singer-Songwriter",
            "Sounds & Other",
            "Techno");

        workspace.TrackGenres.Should().NotContain(new[]
        {
            "HeavyMetal",
            "JazzNeo",
            "MusicalPlays",
            "NewAge",
            "SingerSongwriter",
            "ClassicCompilations",
            "Romantic",
            "Contemporary",
            "Opera",
            "Vocal",
            "Chamber",
            "Compilations",
            "Classic Compilations",
            "Musical",
            "Classic",
            "Other"
        });
    }

    [Fact]
    public void Editor_workspace_lists_disc_media_and_file_metadata_choices()
    {
        var workspace = CreateWorkspace(new FakeEditingService());

        workspace.DiscMediaValues.Should().Equal("CD", "blu-ray", "file");
        workspace.DiscFileFormats.Should().Equal(string.Empty, "Lossless", "Lossy");
        workspace.FileSampleRates.Should().Contain(new[] { "44.1 kHz", "96 kHz", "300+ kHz" });
        workspace.FileBitDepths.Should().Equal("16 bit", "24 bit", "32 bit");
        workspace.FileCodecs.Should().Contain(new[] { "MP3", "Ogg Vorbis", "<other>" });
        workspace.FileBitRates.Should().Contain(new[] { "128 kbps", "320 kbps", "500+ kbps" });
    }

    [Fact]
    public void Disc_edit_view_model_shares_audio_metadata_between_file_and_blu_ray_then_clears_it_for_cd()
    {
        var disc = new DiscEditViewModel(new DiscEditorModel());

        disc.Media.Should().Be("CD");

        disc.Media = "file";

        disc.HasAudioFormatMetadata.Should().BeTrue();
        disc.FileFormat.Should().BeEmpty();
        disc.HasSelectedAudioFormat.Should().BeFalse();

        disc.FileFormat = "Lossless";

        disc.IsLosslessAudioFormat.Should().BeTrue();
        disc.HasSelectedAudioFormat.Should().BeTrue();

        disc.FileSampleRate = "96 kHz";
        disc.FileBitDepth = "24 bit";
        disc.Media = "blu-ray";

        disc.HasAudioFormatMetadata.Should().BeTrue();
        disc.FileFormat.Should().Be("Lossless");
        disc.FileSampleRate.Should().Be("96 kHz");
        disc.FileBitDepth.Should().Be("24 bit");

        disc.FileFormat = "Lossy";

        disc.IsLossyAudioFormat.Should().BeTrue();
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec = "<other>";
        disc.FileBitRate = "500+ kbps";

        disc.FileFormat = string.Empty;

        disc.HasSelectedAudioFormat.Should().BeFalse();
        disc.FileSampleRate.Should().BeNull();
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();

        disc.FileFormat = "Lossy";
        disc.FileSampleRate = "48 kHz";
        disc.FileCodec = "MP3";
        disc.FileBitRate = "320 kbps";
        disc.Media = "CD";

        disc.HasAudioFormatMetadata.Should().BeFalse();
        disc.FileFormat.Should().BeEmpty();
        disc.FileSampleRate.Should().BeNull();
        disc.FileBitDepth.Should().BeNull();
        disc.FileCodec.Should().BeNull();
        disc.FileBitRate.Should().BeNull();
    }

    [Fact]
    public async Task New_track_keeps_track_title_and_music_notes_and_clears_opus()
    {
        var editingService = new FakeEditingService();
        var disc = CreateDisc(id: 10, discIndex: 100, title: "Original Disc");
        disc.Tracks.Single().Opus = "123";
        disc.Tracks.Single().Conductor = "Nikolaus Harnoncourt";
        disc.Tracks.Single().NotesMarkdown = "Source music notes";
        editingService.Discs[10] = disc;
        var workspace = CreateWorkspace(editingService);

        workspace.SelectRow(Row(10, 100, "Original Disc"));
        workspace.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ModeTitle == "New Music" && workspace.SelectedTrack is not null);

        workspace.SelectedTrack!.Title.Should().Be("Track Title");
        workspace.SelectedTrack.Opus.Should().BeNull();
        workspace.SelectedTrack.Composer.Should().Be("Composer");
        workspace.SelectedTrack.Conductor.Should().Be("Nikolaus Harnoncourt");
        workspace.SelectedTrack.NotesMarkdown.Should().Be("Source music notes");
        workspace.ShouldFocusTrackTitle.Should().BeTrue();
        workspace.EditorStatusText.Should().Be("New track (unsaved)");
        workspace.IsEditorStatusWarning.Should().BeTrue();
    }

    [Fact]
    public async Task New_track_partial_performer_deletion_updates_only_the_new_bound_track()
    {
        var editingService = new FakeEditingService();
        var disc = CreateDisc(id: 10, discIndex: 1918, title: "Existing CD");
        const string sourcePerformers =
            "Dame Margaret Price, soprano; Alan Titus, bass-baritone; Philharmonischer Chor M\u00fcnchen";
        disc.Tracks.Single().PerformedBy = sourcePerformers;
        editingService.Discs[10] = disc;
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 1918, "Existing CD"));
        workspace.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ModeTitle == "New Music" && workspace.SelectedTrack is not null);
        var track = workspace.SelectedTrack!;
        track.Id.Should().Be(0);
        track.DiscId.Should().Be(10);
        track.ToModel().PerformedBy.Should().Be(sourcePerformers);

        WpfTestThread.Run(() =>
        {
            var textBox = new TextBox { AcceptsReturn = true };
            BindingOperations.SetBinding(
                textBox,
                TextBox.TextProperty,
                new Binding(nameof(track.PerformedBy))
                {
                    Source = track,
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
            var completion = new PerformerTextCompletion();
            textBox.TextChanged += (_, args) =>
                completion.OnTextChanged(textBox, args, ["Dame Margaret Price, soprano", "Alan Titus, bass-baritone"]);
            textBox.Select(0, "Dame Margaret Price, soprano\r\nAlan Titus, bass-baritone".Length);

            EditingCommands.Delete.Execute(null, textBox);

            textBox.Text.Should().Be("\r\nPhilharmonischer Chor M\u00fcnchen");
            track.ToModel().PerformedBy.Should().Be("Philharmonischer Chor M\u00fcnchen");
        });

        disc.Tracks.Single().PerformedBy.Should().Be(sourcePerformers);
        workspace.HasUnsavedChanges.Should().BeTrue();
    }

    [Fact]
    public async Task Closing_during_new_track_save_keeps_saved_track_and_does_not_reopen_editor()
    {
        var saveStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reloadCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Original Disc");
        editingService.BeforeAddTrackAsync = async (_, _) =>
        {
            saveStarted.TrySetResult();
            await releaseSave.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        editingService.AfterAddTrack = (discId, track) =>
        {
            editingService.Discs[discId].Tracks.Add(new TrackEditorModel
            {
                Id = track.Id,
                DiscId = discId,
                Genre = track.Genre,
                Composer = track.Composer,
                Title = track.Title
            });
        };
        var workspace = CreateWorkspace(
            editingService,
            reloadRowsAsync: () =>
            {
                reloadCompleted.TrySetResult();
                return Task.CompletedTask;
            });

        workspace.SelectRow(Row(10, 100, "Original Disc"));
        workspace.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ModeTitle == "New Music" && workspace.SelectedTrack is not null);
        workspace.SelectedTrack!.Title = "Second Track";

        workspace.NewMusicCommand.Execute(null);
        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        workspace.CloseEditor();
        releaseSave.TrySetResult();
        await reloadCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        editingService.Discs[10].Tracks.Select(track => track.Title)
            .Should().Equal("Track Title", "Second Track");
        workspace.IsEditorOpen.Should().BeFalse();
        workspace.SelectedDisc.Should().BeNull();
        workspace.SelectedTrack.Should().BeNull();
    }

    [Fact]
    public async Task New_disc_from_selected_row_clears_new_disc_fields_but_keeps_intentional_template_fields()
    {
        var editingService = new FakeEditingService();
        var disc = CreateDisc(id: 10, discIndex: 100, title: "Original Disc");
        disc.Media = "file";
        disc.Label = "Source Label";
        disc.Quality = "Source Quality";
        disc.FiledUnder = "Source Filed Under";
        disc.FileFormat = "Lossless";
        disc.FileSampleRate = "96 kHz";
        disc.FileBitDepth = "24 bit";
        disc.NotesMarkdown = "Source disc notes";
        var sourceTrack = disc.Tracks.Single();
        sourceTrack.Opus = "123";
        sourceTrack.Conductor = "Source Conductor";
        sourceTrack.Orchestra = "Source Orchestra";
        sourceTrack.PerformedBy = "Source Performer";
        sourceTrack.NotesMarkdown = "Source music notes";
        editingService.Discs[10] = disc;
        var workspace = CreateWorkspace(editingService);

        workspace.SelectRow(Row(10, 100, "Original Disc"));
        workspace.StartNewDiscCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ModeTitle == "New disc" && workspace.SelectedTrack is not null);

        workspace.SelectedDisc!.Title.Should().BeEmpty();
        workspace.SelectedDisc.Media.Should().Be("file");
        workspace.SelectedDisc.Label.Should().BeEmpty();
        workspace.SelectedDisc.Quality.Should().BeEmpty();
        workspace.SelectedDisc.FiledUnder.Should().BeNull();
        workspace.SelectedDisc.NotesMarkdown.Should().BeEmpty();
        workspace.SelectedDisc.FileFormat.Should().Be("Lossless");
        workspace.SelectedDisc.FileSampleRate.Should().Be("96 kHz");
        workspace.SelectedDisc.FileBitDepth.Should().Be("24 bit");
        workspace.SelectedTrack!.Title.Should().Be("Track Title");
        workspace.SelectedTrack.Genre.Should().Be("Baroque");
        workspace.SelectedTrack.Composer.Should().Be("Composer");
        workspace.SelectedTrack.Opus.Should().BeNull();
        workspace.SelectedTrack.Conductor.Should().Be("Source Conductor");
        workspace.SelectedTrack.Orchestra.Should().Be("Source Orchestra");
        workspace.SelectedTrack.PerformedBy.Should().Be("Source Performer");
        workspace.SelectedTrack.NotesMarkdown.Should().BeEmpty();
        workspace.ShouldFocusDiscTitle.Should().BeTrue();
        workspace.ShouldFocusTrackTitle.Should().BeFalse();
        workspace.EditorStatusText.Should().Be("New disc (unsaved)");
        workspace.IsEditorStatusWarning.Should().BeTrue();
    }

    [Fact]
    public async Task New_disc_without_selected_row_focuses_disc_title()
    {
        var editingService = new FakeEditingService();
        var workspace = CreateWorkspace(editingService);

        workspace.StartNewDiscCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ModeTitle == "New disc" && workspace.SelectedTrack is not null);

        workspace.SelectedDisc!.Title.Should().BeEmpty();
        workspace.SelectedDisc.Media.Should().Be("CD");
        workspace.SelectedTrack!.Title.Should().BeEmpty();
        workspace.SelectedTrack.Opus.Should().BeNull();
        workspace.ShouldFocusDiscTitle.Should().BeTrue();
        workspace.ShouldFocusTrackTitle.Should().BeFalse();
        workspace.EditorStatusText.Should().Be("New disc (unsaved)");
        workspace.IsEditorStatusWarning.Should().BeTrue();
    }

    [Fact]
    public async Task Editor_loads_lookup_values_with_composers_sorted_by_surname_for_the_list()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Selected Disc");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Selected Disc"));

        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ComposerLookupValues.Count > 0);

        workspace.ComposerLookupValues.Select(value => value.ListValue)
            .Should().Equal("Beethoven, Ludwig van", "Mahler, Gustav");
        workspace.ComposerLookupValues.Select(value => value.DisplayValue)
            .Should().Equal("Ludwig van Beethoven", "Gustav Mahler");
        workspace.ConductorLookupValues.Should().Contain("Adam Fischer");
        workspace.OrchestraLookupValues.Should().Contain("Danish Chamber Orchestra");
        workspace.PerformerLookupValues.Should().Contain("Geoffrey Parsons, piano");
        workspace.LabelLookupValues.Should().Contain("Archiv");
    }

    [Fact]
    public void Composer_lookup_type_ahead_returns_all_display_or_list_value_matches()
    {
        var lookupValues = new[]
        {
            new EditorLookupValue("Joseph Haydn", "Haydn, Joseph"),
            new EditorLookupValue("Michael Haydn", "Haydn, Michael"),
            new EditorLookupValue("Leopold Mozart", "Mozart, Leopold"),
            new EditorLookupValue("Wolfgang Amadeus Mozart", "Mozart, Wolfgang Amadeus")
        };

        EditorLookupTypeAhead.FindMatches(lookupValues, "hayd")
            .Select(value => value.ListValue)
            .Should().Equal("Haydn, Joseph", "Haydn, Michael");
        EditorLookupTypeAhead.FindMatches(lookupValues, "moz")
            .Select(value => value.ListValue)
            .Should().Equal("Mozart, Leopold", "Mozart, Wolfgang Amadeus");
    }

    [Fact]
    public void Composer_lookup_type_ahead_ignores_diacritics_and_preserves_canonical_values()
    {
        var lookupValues = new[]
        {
            new EditorLookupValue("Gabriel Fauré", "Fauré, Gabriel"),
            new EditorLookupValue("Camille Saint-Saëns", "Saint-Saëns, Camille")
        };

        EditorLookupTypeAhead.FindMatches(lookupValues, "faure")
            .Should().ContainSingle()
            .Which.Should().Be(lookupValues[0]);
        EditorLookupTypeAhead.FindMatches(lookupValues, "saens")
            .Should().ContainSingle()
            .Which.Should().Be(lookupValues[1]);
    }

    [Fact]
    public void Editable_lookup_type_ahead_filters_strings_without_inventing_a_completion()
    {
        var lookupValues = new[] { "Decca", "Deutsche Grammophon", "EMI" };

        EditorLookupTypeAhead.FindMatches(lookupValues, "de")
            .Should().Equal("Decca", "Deutsche Grammophon");
        EditorLookupTypeAhead.FindMatches(lookupValues, "A label not in the list")
            .Should().BeEmpty();
    }

    [Fact]
    public void Editable_lookup_type_ahead_ignores_diacritics_and_preserves_canonical_values()
    {
        var lookupValues = new[] { "André Anichanov", "André Previn", "Andrés Orozco-Estrada" };

        EditorLookupTypeAhead.FindMatches(lookupValues, "andre pr")
            .Should().Equal("André Previn");
    }

    [Fact]
    public async Task Editable_lookup_fields_keep_independent_suggestion_lists()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Selected Disc");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Selected Disc"));

        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ComposerLookupValues.Count > 0);

        workspace.UpdateLookupSuggestions(EditorLookupField.FiledUnder, "beeth").Should().Be(1);

        workspace.FiledUnderSuggestions.Select(value => value.DisplayValue)
            .Should().Equal("Ludwig van Beethoven");
        workspace.ComposerSuggestions.Select(value => value.DisplayValue)
            .Should().Equal("Ludwig van Beethoven", "Gustav Mahler");
    }

    [Fact]
    public void Track_edit_view_model_shows_performers_as_lines_and_saves_them_as_semicolon_values()
    {
        var track = new TrackEditViewModel(new TrackEditorModel
        {
            PerformedBy = "Lucia Popp, soprano; Geoffrey Parsons, piano"
        });

        track.PerformedBy.Should().Be($"Lucia Popp, soprano{Environment.NewLine}Geoffrey Parsons, piano");

        track.PerformedBy = $"Gustav Mahler{Environment.NewLine}Wiener Philharmoniker";

        track.ToModel().PerformedBy.Should().Be("Gustav Mahler; Wiener Philharmoniker");
    }

    [Fact]
    public void Track_edit_view_model_preserves_trailing_performer_line_break_while_editing()
    {
        var track = new TrackEditViewModel(new TrackEditorModel
        {
            PerformedBy = "Lucia Popp, soprano"
        });

        track.PerformedBy += Environment.NewLine;

        track.PerformedBy.Should().Be($"Lucia Popp, soprano{Environment.NewLine}");
        track.ToModel().PerformedBy.Should().Be("Lucia Popp, soprano");

        track.PerformedBy += "Geoffrey Parsons, piano";

        track.ToModel().PerformedBy.Should().Be("Lucia Popp, soprano; Geoffrey Parsons, piano");
    }


    [Fact]
    public void Performer_keyword_selection_preserves_current_values_and_returns_checked_values()
    {
        var selector = new PerformerKeywordSelectionViewModel(
            new[] { "Geoffrey Parsons, piano", "Lucia Popp, soprano" },
            $"Lucia Popp, soprano{Environment.NewLine}Custom Artist, violin");

        selector.Items.Select(item => item.Value)
            .Should().Equal("Custom Artist, violin", "Geoffrey Parsons, piano", "Lucia Popp, soprano");
        selector.SelectedValues.Should().Equal("Custom Artist, violin", "Lucia Popp, soprano");

        selector.Items.Single(item => item.Value == "Geoffrey Parsons, piano").IsSelected = true;

        selector.SelectedValues.Should().Equal(
            "Custom Artist, violin",
            "Geoffrey Parsons, piano",
            "Lucia Popp, soprano");
    }

    [Fact]
    public async Task Editor_save_validation_rejects_field_limit_and_required_field_violations()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateDisc();
        disc.Title = "";
        disc.Label = new string('L', 257);
        disc.Tracks[0].Title = "";
        disc.Tracks[0].PerformedBy = new string('A', 1025);

        var act = () => service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain(new[]
        {
            "Disc title is required.",
            "Disc label must be 256 characters or fewer.",
            "Track 1 title is required.",
            "Track 1 performed by must be 1024 characters or fewer."
        });
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Close_editor_clears_unsaved_editor_changes_without_saving()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Original Title");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.SelectedDisc!.Title = "Unsaved Title";
        workspace.CloseEditor();

        workspace.IsEditorOpen.Should().BeFalse();
        workspace.SelectedDisc.Should().BeNull();
        editingService.SavedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Ok_updates_track_and_closes_editor_validation_failure_keeps_editor_open()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Original Title");
        var reloadCount = 0;
        var errors = new List<string>();
        var statusMessages = new List<string>();
        var workspace = CreateWorkspace(
            editingService,
            reloadRowsAsync: () =>
            {
                reloadCount++;
                return Task.CompletedTask;
            },
            handleError: errors.Add,
            setStatusMessage: statusMessages.Add);
        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.SelectedTrack!.Title = "Saved Title";
        workspace.SaveCommand.Execute(null);
        await WaitUntilAsync(() => editingService.UpdatedTracks.Count == 1);

        workspace.IsEditorOpen.Should().BeFalse();
        workspace.SelectedDisc.Should().BeNull();
        workspace.SelectedTrack.Should().BeNull();
        workspace.HasUnsavedChanges.Should().BeFalse();
        reloadCount.Should().Be(1);
        statusMessages.Should().Contain("Saved Saved Title");

        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);
        editingService.ThrowOnSave = new CadenzaValidationException(new[]
        {
            "Disc title is required.",
            "Track 1 title is required.",
            "Track 1 composer or performed by is required."
        });
        workspace.SelectedTrack!.Title = "";
        workspace.SaveCommand.Execute(null);
        await WaitUntilAsync(() => workspace.HasDiscTitleValidationError);

        workspace.IsEditorOpen.Should().BeTrue();
        workspace.SelectedDisc.Should().NotBeNull();
        workspace.SelectedTrack.Should().NotBeNull();
        workspace.SelectedTrack!.Title.Should().Be("");
        reloadCount.Should().Be(1);
        errors.Should().BeEmpty();
        workspace.HasTrackTitleValidationError.Should().BeTrue();
        workspace.HasTrackComposerValidationError.Should().BeTrue();
        workspace.HasTrackPerformedByValidationError.Should().BeTrue();

        workspace.SelectedDisc!.Title = "Corrected title";

        workspace.HasDiscTitleValidationError.Should().BeFalse();
        workspace.HasTrackTitleValidationError.Should().BeTrue();
    }

    [Fact]
    public async Task Edit_disc_enables_disc_fields_and_saves_disc_with_current_track()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Original Title");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.IsDiscEditable.Should().BeFalse();
        workspace.IsDiscIndexEditable.Should().BeFalse();
        workspace.EditDiscCommand.CanExecute(null).Should().BeTrue();

        workspace.EditDiscCommand.Execute(null);
        await WaitUntilAsync(() => workspace.IsDiscEditable);

        workspace.ShouldFocusDiscTitle.Should().BeTrue();
        workspace.ShouldFocusTrackTitle.Should().BeFalse();
        workspace.EditDiscCommand.CanExecute(null).Should().BeFalse();
        workspace.IsDiscIndexEditable.Should().BeFalse();
        workspace.EditDiscIndexCommand.CanExecute(null).Should().BeTrue();
        workspace.SelectedDisc!.Title = "Changed Disc";
        workspace.SelectedTrack!.Title = "Changed Track";
        workspace.SaveCommand.Execute(null);
        await WaitUntilAsync(() => editingService.SavedDiscs.Count == 1);

        editingService.SavedDiscs.Single().Title.Should().Be("Changed Disc");
        editingService.SavedDiscs.Single().Tracks.Single().Title.Should().Be("Changed Track");
        workspace.IsEditorOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Edit_disc_id_moves_single_track_through_selection_batch_and_preserves_track_edits()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Original Title");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.IsDiscEditable.Should().BeFalse();
        workspace.IsDiscIndexEditable.Should().BeFalse();
        workspace.EditDiscIndexCommand.CanExecute(null).Should().BeTrue();

        workspace.EditDiscIndexCommand.Execute(null);
        await WaitUntilAsync(() => workspace.IsDiscIndexEditable);

        workspace.IsDiscEditable.Should().BeFalse();
        workspace.ShouldFocusDiscIndex.Should().BeTrue();
        workspace.EditDiscIndexCommand.CanExecute(null).Should().BeFalse();
        workspace.SelectedDisc!.DiscIndexText = "12345";
        workspace.SelectedTrack!.Title = "Changed Track";
        workspace.SelectedTrack.Opus = "Changed Opus";
        var trackId = workspace.SelectedTrack.Id;
        workspace.SaveCommand.Execute(null);
        await WaitUntilAsync(() => editingService.SelectionEdits.Count == 1);

        var edit = editingService.SelectionEdits.Single();
        edit.TrackIds.Should().Equal(trackId);
        edit.ApplyDiscIndex.Should().BeTrue();
        edit.DiscIndex.Should().Be(12345);
        edit.ApplyTrackTitle.Should().BeTrue();
        edit.TrackTitle.Should().Be("Changed Track");
        edit.ApplyTrackOpus.Should().BeTrue();
        edit.TrackOpus.Should().Be("Changed Opus");
        workspace.IsEditorOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Edit_disc_id_is_not_available_for_unsaved_new_track()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, title: "Original Title");
        var workspace = CreateWorkspace(editingService);
        workspace.SelectRow(Row(10, 100, "Original Title"));

        workspace.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.IsDiscIndexEditable.Should().BeFalse();
        workspace.EditDiscIndexCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Delete_track_requires_confirmation_and_closes_editor_after_delete()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000, title: "Original Title");
        var prompt = new RecordingDeleteConfirmationPrompt { Result = true };
        var reloadCount = 0;
        var workspace = CreateWorkspace(
            editingService,
            reloadRowsAsync: () =>
            {
                reloadCount++;
                return Task.CompletedTask;
            },
            deleteConfirmationPrompt: prompt);
        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.DeleteTrackCommand.CanExecute(null).Should().BeTrue();
        workspace.DeleteTrackCommand.Execute(null);
        await WaitUntilAsync(() => editingService.DeletedTrackIds.Count == 1);

        prompt.Plans.Should().ContainSingle()
            .Which.Tracks.Should().ContainSingle()
            .Which.TrackId.Should().Be(1000);
        editingService.DeletedTrackIds.Should().Equal(1000);
        workspace.IsEditorOpen.Should().BeFalse();
        reloadCount.Should().Be(1);
    }

    [Fact]
    public async Task Delete_track_cancel_keeps_editor_open_and_does_not_delete()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 1000, title: "Original Title");
        var prompt = new RecordingDeleteConfirmationPrompt { Result = false };
        var workspace = CreateWorkspace(editingService, deleteConfirmationPrompt: prompt);
        workspace.SelectRow(Row(10, 100, "Original Title"));
        workspace.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => workspace.SelectedDisc is not null);

        workspace.DeleteTrackCommand.Execute(null);
        await WaitUntilAsync(() => prompt.Plans.Count == 1);

        editingService.DeletedTrackIds.Should().BeEmpty();
        workspace.IsEditorOpen.Should().BeTrue();
    }

    [Fact]
    public async Task Selection_editor_status_reports_track_and_disc_counts()
    {
        var editingService = new FakeEditingService();
        var disc = CreateDisc(id: 10, discIndex: 100, trackId: 100, title: "Original Title");
        disc.Tracks.Add(new TrackEditorModel
        {
            Id = 101,
            DiscId = 10,
            Genre = "Baroque",
            Title = "Second Track",
            Composer = "Composer"
        });
        editingService.Discs[10] = disc;
        var workspace = CreateWorkspace(editingService);

        await workspace.OpenEditTrackSelectionAsync(new[]
        {
            Row(10, 100, "Original Title", 100),
            Row(10, 100, "Original Title", 101)
        });

        workspace.EditorStatusText.Should().Be("Editing 2 tracks on 1 disc");
        workspace.IsEditorStatusWarning.Should().BeFalse();
    }

    [Fact]
    public async Task Selection_editor_uses_editor_fields_except_track_title_and_opus_and_saves_changed_fields()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 100, title: "First Disc");
        editingService.Discs[20] = CreateDisc(id: 20, discIndex: 200, trackId: 200, title: "Second Disc");
        var workspace = CreateWorkspace(editingService);

        await workspace.OpenEditTrackSelectionAsync(new[]
        {
            Row(10, 100, "First Disc"),
            Row(20, 200, "Second Disc")
        });

        workspace.IsEditorOpen.Should().BeTrue();
        workspace.ModeTitle.Should().Be("Edit Selection");
        workspace.EditorStatusText.Should().Be("Editing 2 tracks across 2 discs");
        workspace.IsEditorStatusWarning.Should().BeFalse();
        workspace.IsDiscEditable.Should().BeTrue();
        workspace.IsDiscIndexEditable.Should().BeFalse();
        workspace.EditDiscIndexCommand.CanExecute(null).Should().BeTrue();
        workspace.IsTrackTitleVisible.Should().BeFalse();
        workspace.IsOpusVisible.Should().BeFalse();
        workspace.SelectedDisc!.DiscIndexText.Should().BeEmpty();

        workspace.EditDiscIndexCommand.Execute(null);
        await WaitUntilAsync(() => workspace.IsDiscIndexEditable);
        workspace.SelectedDisc.DiscIndexText = "300";
        workspace.SelectedDisc.Media = "file";
        workspace.SelectedDisc.FileFormat = "Lossless";
        workspace.SelectedDisc.FileSampleRate = "96 kHz";
        workspace.SelectedDisc.FileBitDepth = "24 bit";
        workspace.SelectedDisc.FiledUnder = "New Filed Under";
        workspace.SelectedTrack!.Genre = "Modern";
        workspace.SelectedTrack.Conductor = "New Conductor";
        workspace.SelectedTrack.Title = "Ignored Title";
        workspace.SelectedTrack.Opus = "Ignored Opus";
        workspace.SaveCommand.Execute(null);

        await WaitUntilAsync(() => editingService.SelectionEdits.Count == 1);

        var edit = editingService.SelectionEdits.Single();
        edit.TrackIds.Should().Equal(100, 200);
        edit.ApplyDiscIndex.Should().BeTrue();
        edit.DiscIndex.Should().Be(300);
        edit.ApplyGenre.Should().BeTrue();
        edit.Genre.Should().Be("Modern");
        edit.ApplyDiscMedia.Should().BeTrue();
        edit.DiscMedia.Should().Be("file");
        edit.ApplyDiscFileFormat.Should().BeTrue();
        edit.DiscFileFormat.Should().Be("Lossless");
        edit.ApplyDiscFileSampleRate.Should().BeTrue();
        edit.DiscFileSampleRate.Should().Be("96 kHz");
        edit.ApplyDiscFileBitDepth.Should().BeTrue();
        edit.DiscFileBitDepth.Should().Be("24 bit");
        edit.ApplyDiscFiledUnder.Should().BeTrue();
        edit.DiscFiledUnder.Should().Be("New Filed Under");
        edit.ApplyConductor.Should().BeTrue();
        edit.Conductor.Should().Be("New Conductor");
        edit.ApplyOrchestra.Should().BeFalse();
    }

    [Fact]
    public async Task Selection_editor_does_not_apply_blank_mixed_disc_index_when_other_fields_are_changed()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 100, title: "First Disc");
        editingService.Discs[20] = CreateDisc(id: 20, discIndex: 200, trackId: 200, title: "Second Disc");
        var workspace = CreateWorkspace(editingService);

        await workspace.OpenEditTrackSelectionAsync(new[]
        {
            Row(10, 100, "First Disc"),
            Row(20, 200, "Second Disc")
        });

        workspace.SelectedDisc!.DiscIndex.Should().Be(0);
        workspace.SelectedDisc.DiscIndexText.Should().BeEmpty();

        workspace.SelectedTrack!.Conductor = "New Conductor";
        workspace.SaveCommand.Execute(null);

        await WaitUntilAsync(() => editingService.SelectionEdits.Count == 1);

        var edit = editingService.SelectionEdits.Single();
        edit.ApplyDiscIndex.Should().BeFalse();
        edit.DiscIndex.Should().Be(0);
        edit.ApplyConductor.Should().BeTrue();
    }

    [Fact]
    public async Task Selection_editor_treats_explicit_zero_disc_index_as_an_attempted_invalid_edit()
    {
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 100, title: "First Disc");
        editingService.Discs[20] = CreateDisc(id: 20, discIndex: 200, trackId: 200, title: "Second Disc");
        var workspace = CreateWorkspace(editingService);

        await workspace.OpenEditTrackSelectionAsync(new[]
        {
            Row(10, 100, "First Disc"),
            Row(20, 200, "Second Disc")
        });

        workspace.EditDiscIndexCommand.Execute(null);
        await WaitUntilAsync(() => workspace.IsDiscIndexEditable);
        workspace.SelectedDisc!.DiscIndexText = "0";
        workspace.SelectedTrack!.Conductor = "New Conductor";
        workspace.SaveCommand.Execute(null);

        await WaitUntilAsync(() => editingService.SelectionEdits.Count == 1);

        var edit = editingService.SelectionEdits.Single();
        edit.ApplyDiscIndex.Should().BeTrue();
        edit.DiscIndex.Should().Be(0);
    }

    [Fact]
    public async Task Selection_editor_ignores_stale_overlapping_loads()
    {
        var releaseFirstLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstLoadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 100, title: "First Disc");
        editingService.Discs[20] = CreateDisc(id: 20, discIndex: 200, trackId: 200, title: "Second Disc");
        editingService.BeforeLoadDiscAsync = async discId =>
        {
            if (discId != 10)
            {
                return;
            }

            firstLoadStarted.TrySetResult();
            await releaseFirstLoad.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        var workspace = CreateWorkspace(editingService);

        var staleMixedLoad = workspace.OpenEditTrackSelectionAsync(new[]
        {
            Row(10, 100, "First Disc"),
            Row(20, 200, "Second Disc")
        });
        await firstLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        await workspace.OpenEditTrackSelectionAsync(new[]
        {
            Row(20, 200, "Second Disc")
        });

        workspace.SelectedDisc!.DiscIndexText.Should().Be("200");

        releaseFirstLoad.TrySetResult();
        await staleMixedLoad.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        workspace.SelectedDisc!.DiscIndexText.Should().Be("200");
        workspace.SelectedDisc.Title.Should().Be("Second Disc");
    }

    [Fact]
    public async Task Single_track_editor_ignores_stale_overlapping_loads()
    {
        var releaseFirstLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstLoadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(id: 10, discIndex: 100, trackId: 100, title: "First Disc");
        editingService.Discs[20] = CreateDisc(id: 20, discIndex: 200, trackId: 200, title: "Second Disc");
        editingService.BeforeLoadDiscAsync = async discId =>
        {
            if (discId != 10)
            {
                return;
            }

            firstLoadStarted.TrySetResult();
            await releaseFirstLoad.Task.WaitAsync(TestContext.Current.CancellationToken);
        };
        var workspace = CreateWorkspace(editingService);

        workspace.SelectRow(Row(10, 100, "First Disc"));
        var staleLoad = workspace.OpenEditTrackForCurrentSelectionAsync();
        await firstLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        workspace.SelectRow(Row(20, 200, "Second Disc"));
        await workspace.OpenEditTrackForCurrentSelectionAsync();

        workspace.SelectedDisc!.Id.Should().Be(20);
        workspace.SelectedTrack!.Id.Should().Be(200);

        releaseFirstLoad.TrySetResult();
        await staleLoad.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        workspace.SelectedDisc!.Id.Should().Be(20);
        workspace.SelectedDisc.Title.Should().Be("Second Disc");
        workspace.SelectedTrack!.Id.Should().Be(200);
    }

    private static DiscEditorWorkspaceViewModel CreateWorkspace(
        ICadenzaEditingService editingService,
        Func<Task>? reloadRowsAsync = null,
        Action<string>? handleError = null,
        Action<string>? setStatusMessage = null,
        IDeleteConfirmationPrompt? deleteConfirmationPrompt = null,
        Func<DeletePlanModel, Task>? reloadRowsAfterDeleteAsync = null,
        AudioLocationPresentationService? audioLocations = null)
    {
        return new DiscEditorWorkspaceViewModel(
            editingService,
            async action =>
            {
                try
                {
                    await action();
                }
                catch (CadenzaValidationException exception)
                {
                    handleError?.Invoke(string.Join(Environment.NewLine, exception.Errors));
                }
                catch (Exception exception)
                {
                    handleError?.Invoke(exception.Message);
                }
            },
            () => true,
            reloadRowsAsync ?? (() => Task.CompletedTask),
            _ => reloadRowsAsync?.Invoke() ?? Task.CompletedTask,
            setStatusMessage ?? (_ => { }),
            deleteConfirmationPrompt,
            reloadRowsAfterDeleteAsync,
            goToDiscAsync: null,
            audioLocations);
    }

    private static AudioLocationFixture CreateAudioLocationFixture(
        IAudioLocationStartupScanService? startupScanService = null)
    {
        var root = new AudioStorageRoot(
            "NeoclassicalMusic",
            "MUSIC",
            @"F:\MUSIC\NEOCLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var discLocation = new AudioDiscLocationObservation(
            root.Key,
            "Selected Disc #0100",
            100,
            null,
            AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            10,
            DateTime.UtcNow,
            DateTime.UtcNow);
        var audioFileLocation = new AudioFileLocationObservation(
            discLocation,
            "01 - Track.flac",
            1,
            AudioLocationStatus.Known,
            DateTime.UtcNow,
            DateTime.UtcNow);
        var state = new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [root],
            [new AudioCatalogTrack(10, 100, "Selected Disc", 1000, 1, "Track Title", "Neoclassical")],
            [discLocation],
            [audioFileLocation]);
        var snapshot = new FakeAudioSnapshot(state);
        var scanService = new FakeAudioScanService();
        return new AudioLocationFixture(
            new AudioLocationPresentationService(
                snapshot,
                scanService,
                startupScanService: startupScanService),
            scanService,
            snapshot);
    }

    private static LibraryViewRow Row(int discId, int discIndex, string discTitle, int? trackId = null)
    {
        return new LibraryViewRow(
            discId,
            trackId ?? discId * 10,
            discIndex,
            discTitle,
            "Category",
            null,
            discTitle,
            null,
            null,
            null,
            null,
            "baroque");
    }

    private static DiscEditorModel CreateDisc(
        int id = 10,
        int discIndex = 100,
        int trackId = 1000,
        string title = "Disc Title")
    {
        var disc = new DiscEditorModel
        {
            Id = id,
            DiscIndex = discIndex,
            Title = title,
            Label = "Label",
            FiledUnder = "Filed Under"
        };
        disc.Tracks.Add(new TrackEditorModel
        {
            Id = trackId,
            DiscId = id,
            Genre = "Baroque",
            Title = "Track Title",
            Composer = "Composer"
        });

        return disc;
    }

    private static EditorLookupModel CreateLookups(string composer)
    {
        return new EditorLookupModel([composer], [], [], [], []);
    }

    private static Task WaitUntilAsync(Func<bool> condition) =>
        TestWait.UntilAsync(condition, timeout: TimeSpan.FromSeconds(2));

    // Records editor loads and writes and lets tests control asynchronous responses and validation failure.
    private sealed class FakeEditingService : ICadenzaEditingService
    {
        public Dictionary<int, DiscEditorModel> Discs { get; } = new();

        public List<int> LoadedDiscIds { get; } = new();

        public List<DiscEditorModel> SavedDiscs { get; } = new();

        public List<TrackEditorModel> UpdatedTracks { get; } = new();

        public List<TrackEditorModel> AddedTracks { get; } = new();

        public List<TrackSelectionEditModel> SelectionEdits { get; } = new();

        public List<int> DeletedTrackIds { get; } = new();

        public List<int> DeletedDiscIds { get; } = new();

        public Func<int, Task>? BeforeLoadDiscAsync { get; set; }

        public Func<int, TrackEditorModel, Task>? BeforeAddTrackAsync { get; set; }

        public Action<int, TrackEditorModel>? AfterAddTrack { get; set; }

        public Exception? ThrowOnSave { get; set; }

        public Func<string?, CancellationToken, Task<EditorLookupModel>>? LoadLookupsAsync { get; set; }

        public async Task<DiscEditorModel?> GetDiscForEditingAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            if (BeforeLoadDiscAsync is not null)
            {
                await BeforeLoadDiscAsync(discId);
            }

            LoadedDiscIds.Add(discId);
            return Discs.TryGetValue(discId, out var disc) ? Clone(disc) : null;
        }

        public Task<EditorLookupModel> GetEditorLookupsAsync(
            string? genre,
            CancellationToken cancellationToken = default)
        {
            if (LoadLookupsAsync is not null)
            {
                return LoadLookupsAsync(genre, cancellationToken);
            }

            return Task.FromResult(new EditorLookupModel(
                new[] { "Gustav Mahler", "Ludwig van Beethoven" },
                new[] { "Adam Fischer" },
                new[] { "Danish Chamber Orchestra" },
                new[] { "Geoffrey Parsons, piano" },
                new[] { "Archiv" }));
        }

        public Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            SavedDiscs.Add(Clone(disc));
            return Task.CompletedTask;
        }

        public Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
            DiscEditorModel disc,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            SavedDiscs.Add(Clone(disc));
            return Task.FromResult(new SavedTrackIdentity(disc.Id, disc.Tracks.First().Id));
        }

        public async Task<SavedTrackIdentity> AddTrackAsync(
            int discId,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            if (BeforeAddTrackAsync is not null)
            {
                await BeforeAddTrackAsync(discId, track);
            }

            AddedTracks.Add(track);
            AfterAddTrack?.Invoke(discId, track);
            return new SavedTrackIdentity(discId, track.Id);
        }

        public Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
            DiscEditorModel disc,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            SavedDiscs.Add(Clone(disc));
            AddedTracks.Add(track);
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

            var savedDisc = Clone(disc);
            var existingTrack = savedDisc.Tracks.SingleOrDefault(candidate => candidate.Id == track.Id);

            if (existingTrack is not null)
            {
                savedDisc.Tracks.Remove(existingTrack);
            }

            savedDisc.Tracks.Add(track);
            SavedDiscs.Add(savedDisc);
            UpdatedTracks.Add(track);
            return Task.FromResult(new SavedTrackIdentity(disc.Id, track.Id));
        }

        public Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
            TrackSelectionEditModel edit,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            SelectionEdits.Add(edit);
            var firstTrackId = edit.TrackIds.FirstOrDefault();
            return Task.FromResult(new TrackSelectionEditResult(
                edit.TrackIds.Count,
                firstTrackId == 0 ? null : 10,
                firstTrackId == 0 ? null : firstTrackId));
        }

        public Task<DeletePlanModel> PreviewDeleteTracksAsync(
            IReadOnlyCollection<int> trackIds,
            CancellationToken cancellationToken = default)
        {
            var tracks = trackIds
                .SelectMany(trackId => Discs.Values
                    .SelectMany(disc => disc.Tracks
                        .Where(track => track.Id == trackId)
                        .Select(track => new DeleteTrackModel(
                            track.Id,
                            disc.Id,
                            disc.DiscIndex,
                            disc.Title,
                            track.Title))))
                .ToArray();
            return Task.FromResult(new DeletePlanModel(tracks, Array.Empty<DeleteDiscModel>()));
        }

        public Task<DeletePlanModel> PreviewDeleteDiscAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            var disc = Discs[discId];
            return Task.FromResult(new DeletePlanModel(
                disc.Tracks
                    .Select(track => new DeleteTrackModel(track.Id, disc.Id, disc.DiscIndex, disc.Title, track.Title))
                    .ToArray(),
                new[] { new DeleteDiscModel(disc.Id, disc.DiscIndex, disc.Title, disc.Tracks.Count) }));
        }

        public Task<DeleteResultModel> DeleteTracksAsync(
            IReadOnlyCollection<int> trackIds,
            CancellationToken cancellationToken = default)
        {
            DeletedTrackIds.AddRange(trackIds);
            return Task.FromResult(new DeleteResultModel(trackIds.Count, 0));
        }

        public Task<DeleteResultModel> DeleteDiscAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            DeletedDiscIds.Add(discId);
            return Task.FromResult(new DeleteResultModel(Discs[discId].Tracks.Count, 1));
        }

        private static DiscEditorModel Clone(DiscEditorModel source)
        {
            var result = new DiscEditorModel
            {
                Id = source.Id,
                DiscIndex = source.DiscIndex,
                Media = source.Media,
                Title = source.Title,
                Label = source.Label,
                Quality = source.Quality,
                FiledUnder = source.FiledUnder,
                FileFormat = source.FileFormat,
                FileSampleRate = source.FileSampleRate,
                FileBitDepth = source.FileBitDepth,
                FileCodec = source.FileCodec,
                FileBitRate = source.FileBitRate,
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
                    PerformedBy = track.PerformedBy,
                    NotesMarkdown = track.NotesMarkdown
                });
            }

            return result;
        }
    }

    // Records the current delete plan and returns the chosen confirmation response.
    private sealed class RecordingDeleteConfirmationPrompt : IDeleteConfirmationPrompt
    {
        public bool Result { get; init; }

        public List<DeletePlanModel> Plans { get; } = new();

        public Task<bool> ConfirmDeleteAsync(DeletePlanModel plan)
        {
            Plans.Add(plan);
            return Task.FromResult(Result);
        }
    }

    // Groups the editor's shared filepath service with the scan and snapshot state the tests control.
    private sealed record AudioLocationFixture(
        AudioLocationPresentationService Service,
        FakeAudioScanService ScanService,
        FakeAudioSnapshot Snapshot);

    // Changes startup progress on demand to verify when the editor's filepath refresh becomes available.
    private sealed class MutableStartupScanService(AudioLocationStartupScanState current)
        : IAudioLocationStartupScanService
    {
        public AudioLocationStartupScanState Current { get; private set; } = current;

        public Task Completion => Task.CompletedTask;

        public event EventHandler? StateChanged;

        public void Start(CancellationToken cancellationToken = default)
        {
        }

        public void Publish(AudioLocationStartupScanState state)
        {
            Current = state;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Publishes an updated snapshot so tests can observe how an open draft rebases its catalog metadata.
    private sealed class FakeAudioSnapshot : IAudioLocationSnapshot
    {
        public FakeAudioSnapshot(AudioLocationSnapshotState current)
        {
            Current = current;
        }

        public AudioLocationSnapshotState Current { get; private set; }
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

        // Changes the fixture genre and publishes it to the editor without replacing user-entered draft fields.
        public Task PublishGenreAsync(string genre)
        {
            Current = Current with { CatalogTracks = Current.CatalogTracks.Select(track => track with { Genre = genre }).ToArray() };
            return RefreshAsync();
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            Current = Current with { Version = Current.Version + 1 };
            Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
            return Task.CompletedTask;
        }
    }

    // Counts editor-initiated scans and returns a fixture result without traversing directories.
    private sealed class FakeAudioScanService : IAudioLocationScanService
    {
        public int ScanCount { get; private set; }

        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            AudioLocationSnapshotRefreshMode snapshotRefreshMode =
                AudioLocationSnapshotRefreshMode.AfterScan,
            bool waitForAvailability = false)
        {
            ScanCount++;
            var now = DateTime.UtcNow;
            return Task.FromResult(new AudioLocationScanResult(
                request.RootKey, now, now, true, [], [], []));
        }
    }

    // Captures the domain disc update produced by a real editor service in a view-model scenario.
    private sealed class FakeDiscRepository : IDiscRepository
    {
        public Disc? UpdatedDisc { get; private set; }

        public Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        public Task<Disc?> GetDiscWithTracksByIdAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Disc?>(null);
        }

        public Task<bool> DiscIndexExistsAsync(
            int discIndex,
            int? excludingDiscId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(1);
        }

        public Task DeleteTracksAndDiscsAsync(
            IReadOnlyCollection<int> trackIds,
            IReadOnlyCollection<int> discIds,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<Disc> AddDiscAsync(Disc disc, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(disc);
        }

        public Task<Track> AddTrackAsync(int discId, Track track, CancellationToken cancellationToken = default)
        {
            track.DiscId = discId;
            return Task.FromResult(track);
        }

        public Task<Track> UpdateDiscAndAddTrackAsync(
            Disc disc,
            Track track,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false)
        {
            UpdatedDisc = disc;
            track.DiscId = disc.Id;
            return Task.FromResult(track);
        }

        public Task<Track> UpdateTrackAsync(
            int discId,
            Track track,
            CancellationToken cancellationToken = default,
            bool applyGenre = true)
        {
            track.DiscId = discId;
            return Task.FromResult(track);
        }

        public Task UpdateDiscAsync(
            Disc disc,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false,
            IReadOnlyCollection<int>? genreTrackIds = null)
        {
            UpdatedDisc = disc;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
            IReadOnlyCollection<Disc> discsToUpdate,
            IReadOnlyCollection<Track> tracks,
            Disc? discToCreate,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false,
            bool applyGenre = true)
        {
            return Task.FromResult<IReadOnlyCollection<SavedTrackIdentity>>(
                tracks.Select(track => new SavedTrackIdentity(
                        track.DiscId == 0 ? discToCreate?.Id ?? 0 : track.DiscId,
                        track.Id))
                    .ToArray());
        }
    }
}
