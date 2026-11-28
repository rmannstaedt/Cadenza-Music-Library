using FluentAssertions;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies whether a browser viewport follows an editor session or yields to deliberate navigation.
public sealed class EditorViewportFollowSessionTests
{
    [Fact]
    public void Start_requires_a_visible_positive_source_disc()
    {
        var session = new EditorViewportFollowSession();

        session.Start(10, sourceDiscIsVisible: false, currentEditorSessionVersion: 5);
        session.IsActive.Should().BeFalse();

        session.Start(null, sourceDiscIsVisible: true, currentEditorSessionVersion: 5);
        session.IsActive.Should().BeFalse();

        session.Start(10, sourceDiscIsVisible: true, currentEditorSessionVersion: 5);
        session.IsActive.Should().BeTrue();
        session.FollowedDiscId.Should().Be(10);
    }

    [Fact]
    public void User_view_change_keeps_follow_while_the_disc_remains_visible()
    {
        var session = StartedSession();

        session.MarkUserViewChange();
        session.SettleUserViewChange(followedDiscIsVisible: true);

        session.IsActive.Should().BeTrue();
        session.FollowedDiscId.Should().Be(10);
    }

    [Fact]
    public void User_view_change_permanently_ends_follow_after_the_disc_leaves_the_viewport()
    {
        var session = StartedSession();

        session.MarkUserViewChange();
        session.SettleUserViewChange(followedDiscIsVisible: false);
        session.MarkUserViewChange();
        session.SettleUserViewChange(followedDiscIsVisible: true);

        session.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Application_reload_does_not_end_follow()
    {
        var session = StartedSession();

        session.TryAcceptSavedRow(
                Request(10, 100, createdNewDisc: false),
                targetRowIsAvailable: false)
            .Should()
            .BeFalse();

        session.IsActive.Should().BeTrue();
        session.FollowedDiscId.Should().Be(10);
    }

    [Fact]
    public void Existing_disc_save_is_accepted_only_for_the_followed_disc_and_available_row()
    {
        var session = StartedSession();

        session.TryAcceptSavedRow(
                Request(20, 200, createdNewDisc: false),
                targetRowIsAvailable: true)
            .Should()
            .BeFalse();
        session.TryAcceptSavedRow(
                Request(10, 100, createdNewDisc: false),
                targetRowIsAvailable: true)
            .Should()
            .BeTrue();
    }

    [Fact]
    public void Available_new_disc_save_transfers_follow()
    {
        var session = StartedSession();

        session.TryAcceptSavedRow(
                Request(20, 200, createdNewDisc: true),
                targetRowIsAvailable: true)
            .Should()
            .BeTrue();

        session.FollowedDiscId.Should().Be(20);
    }

    [Fact]
    public void Unavailable_new_disc_save_ends_follow_without_positioning()
    {
        var session = StartedSession();

        session.TryAcceptSavedRow(
                Request(20, 200, createdNewDisc: true),
                targetRowIsAvailable: false)
            .Should()
            .BeFalse();

        session.IsActive.Should().BeFalse();
    }

    [Fact]
    public void End_invalidates_the_session_generation()
    {
        var session = StartedSession();
        var startedGeneration = session.Generation;

        session.End();

        session.Generation.Should().BeGreaterThan(startedGeneration);
        session.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Save_from_a_stale_editor_session_is_rejected()
    {
        var session = StartedSession();

        session.TryAcceptSavedRow(
                new EditorBrowserReloadRequest(
                    10,
                    100,
                    createdNewDisc: false,
                    editorSessionVersion: 6),
                targetRowIsAvailable: true)
            .Should()
            .BeFalse();

        session.FollowedDiscId.Should().Be(10);
    }

    private static EditorViewportFollowSession StartedSession()
    {
        var session = new EditorViewportFollowSession();
        session.Start(10, sourceDiscIsVisible: true, currentEditorSessionVersion: 5);
        return session;
    }

    private static EditorBrowserReloadRequest Request(
        int discId,
        int trackId,
        bool createdNewDisc)
    {
        return new EditorBrowserReloadRequest(
            discId,
            trackId,
            createdNewDisc,
            editorSessionVersion: 5);
    }
}
