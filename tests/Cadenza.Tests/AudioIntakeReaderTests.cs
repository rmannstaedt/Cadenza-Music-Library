using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Filesystem;
using FluentAssertions;

namespace Cadenza.Tests;

// Exercises the real Windows intake reader with disposable storage.
public sealed class AudioIntakeReaderTests
{
    [Fact]
    public async Task Only_files_beneath_the_configured_intake_appear_in_its_snapshot()
    {
        var token = TestContext.Current.CancellationToken;
        var staging = Directory.CreateTempSubdirectory("CadenzaIntake-");
        try
        {
            var unfiled = Directory.CreateDirectory(Path.Combine(staging.FullName, "-incoming-", "A new recording"));
            var genre = Directory.CreateDirectory(Path.Combine(staging.FullName, "CLASSICAL", "0123 Recorded disc"));
            var audio = Path.Combine(unfiled.FullName, "01 Work.FLAC");
            await File.WriteAllTextAsync(audio, "fixture", token);
            await File.WriteAllTextAsync(Path.Combine(unfiled.FullName, "notes.txt"), "fixture", token);
            await File.WriteAllTextAsync(Path.Combine(genre.FullName, "02 Catalog.flac"), "fixture", token);
            await File.WriteAllTextAsync(Path.Combine(staging.FullName, "03 Outside intake.flac"), "fixture", token);

            using var intake = new AudioIntakeSnapshot(new WindowsAudioIntakeReader(staging.FullName));
            await intake.RefreshAsync(token);
            intake.Current.Status.Should().Be(AudioIntakeStatus.Available);
            intake.Current.RelativeFilePaths.Should().Equal(@"A new recording\01 Work.FLAC");

            File.Move(audio, Path.Combine(genre.FullName, "01 Processed.flac"));
            await intake.RefreshAsync(token);
            intake.Current.Status.Should().Be(AudioIntakeStatus.Available);
            intake.Current.RelativeFilePaths.Should().BeEmpty();
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_empty_reachable_intake_is_distinct_from_unavailable_storage()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = Directory.CreateTempSubdirectory("CadenzaIntake-");
        try
        {
            var staging = Directory.CreateDirectory(Path.Combine(fixture.FullName, "NEW"));
            using var intake = new AudioIntakeSnapshot(new WindowsAudioIntakeReader(staging.FullName));
            await intake.RefreshAsync(token);
            intake.Current.Status.Should().Be(AudioIntakeStatus.Available);
            intake.Current.RelativeFilePaths.Should().BeEmpty();

            var queue = Directory.CreateDirectory(Path.Combine(staging.FullName, "-incoming-"));
            await File.WriteAllTextAsync(Path.Combine(queue.FullName, "Previously found.flac"), "fixture", token);
            await intake.RefreshAsync(token);
            intake.Current.RelativeFilePaths.Should().ContainSingle();

            Directory.Move(staging.FullName, Path.Combine(fixture.FullName, "OFFLINE"));
            await intake.RefreshAsync(token);
            intake.Current.Status.Should().Be(AudioIntakeStatus.Unavailable);
            intake.Current.RelativeFilePaths.Should().BeEmpty();

            var disabled = await new WindowsAudioIntakeReader(string.Empty).ReadAsync(token);
            disabled.Status.Should().Be(AudioIntakeStatus.Disabled);
        }
        finally
        {
            fixture.Delete(recursive: true);
        }
    }
}
