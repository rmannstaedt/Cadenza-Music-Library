using System.Text;
using FluentAssertions;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Tests;

// Checks the two-pass association contract and rejects missing or unusable executable results.
public sealed class WindowsFileAssociationExecutableResolverTests
{
    [Fact]
    public void Resolver_uses_two_pass_unicode_lookup_and_returns_existing_executable()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "Player Ω.exe");
        File.WriteAllText(executable, "test");
        var calls = new List<AssociationCall>();
        var resolver = new WindowsFileAssociationExecutableResolver(Query);

        var result = resolver.ResolveExecutable("flac");

        result.Should().Be(executable);
        calls.Should().HaveCount(2);
        calls[0].Should().Be(new AssociationCall(2, ".flac", "open", false));
        calls[1].Should().Be(new AssociationCall(2, ".flac", "open", true));

        int Query(
            uint flags,
            uint associationString,
            string association,
            string? extra,
            StringBuilder? output,
            ref uint outputLength)
        {
            calls.Add(new AssociationCall(
                associationString,
                association,
                extra,
                output is not null));

            if (output is null)
            {
                outputLength = (uint)executable.Length + 1;
                return 1;
            }

            output.Append(executable);
            outputLength = (uint)executable.Length;
            return 0;
        }
    }

    [Fact]
    public void Resolver_returns_null_when_windows_reports_no_association()
    {
        var resolver = new WindowsFileAssociationExecutableResolver(Query);

        resolver.ResolveExecutable(".flac").Should().BeNull();

        static int Query(
            uint flags,
            uint associationString,
            string association,
            string? extra,
            StringBuilder? output,
            ref uint outputLength)
        {
            outputLength = 0;
            return 1;
        }
    }

    [Theory]
    [InlineData("Player.exe")]
    [InlineData(@"C:\Missing\Player.exe")]
    public void Resolver_rejects_relative_or_missing_executable(string executable)
    {
        var resolver = new WindowsFileAssociationExecutableResolver(Query);

        resolver.ResolveExecutable(".flac").Should().BeNull();

        int Query(
            uint flags,
            uint associationString,
            string association,
            string? extra,
            StringBuilder? output,
            ref uint outputLength)
        {
            if (output is null)
            {
                outputLength = (uint)executable.Length + 1;
                return 1;
            }

            output.Append(executable);
            return 0;
        }
    }

    [Fact]
    public void Resolver_contains_failed_second_lookup()
    {
        var resolver = new WindowsFileAssociationExecutableResolver(Query);

        resolver.ResolveExecutable(".flac").Should().BeNull();

        static int Query(
            uint flags,
            uint associationString,
            string association,
            string? extra,
            StringBuilder? output,
            ref uint outputLength)
        {
            if (output is null)
            {
                outputLength = 260;
                return 1;
            }

            return unchecked((int)0x80004005);
        }
    }

    // Captures native association-query arguments to verify both buffer-size and result calls.
    private sealed record AssociationCall(
        uint AssociationString,
        string Association,
        string? Extra,
        bool HasOutputBuffer);

    // Owns the temporary executable path used to test validation of reported associations.
    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "CadenzaAssociationResolverTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
