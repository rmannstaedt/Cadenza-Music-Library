using FluentAssertions;

namespace Cadenza.Tests;

// Checks that a performance run selects the exact artifact and label provided by the caller.
public sealed class PerformanceArtifactTargetTests
{
    [Fact]
    public void Resolve_uses_the_test_output_executable_by_default()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "Cadenza.exe");
        File.WriteAllBytes(executable, []);

        var target = PerformanceArtifactTarget.Resolve(directory.Path, null, null);

        target.Should().Be(new PerformanceArtifactTarget("test-output", executable, false));
    }

    [Fact]
    public void Resolve_uses_an_explicit_published_executable_and_variant()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "Cadenza.exe");
        File.WriteAllBytes(executable, []);

        var target = PerformanceArtifactTarget.Resolve(
            AppContext.BaseDirectory,
            executable,
            "r2r");

        target.Should().Be(new PerformanceArtifactTarget("r2r", executable, true));
    }

    [Fact]
    public void Resolve_rejects_a_missing_explicit_executable()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "Cadenza.exe");

        var action = () => PerformanceArtifactTarget.Resolve(
            AppContext.BaseDirectory,
            missingPath,
            "candidate");

        action.Should().Throw<FileNotFoundException>()
            .WithMessage($"*{missingPath}*");
    }

    [Fact]
    public void Resolve_rejects_a_variant_that_would_break_the_report_delimiter()
    {
        using var directory = new TemporaryDirectory();
        var executable = Path.Combine(directory.Path, "Cadenza.exe");
        File.WriteAllBytes(executable, []);

        var action = () => PerformanceArtifactTarget.Resolve(
            AppContext.BaseDirectory,
            executable,
            "r2r|candidate");

        action.Should().Throw<InvalidOperationException>()
            .WithMessage("*letters, digits, hyphens, underscores, and periods*");
    }

    [Fact]
    public void Measurement_report_line_is_machine_readable_and_invariant()
    {
        var measurement = new PerformanceMeasurement(
            "r2r",
            "startup",
            @"C:\artifact\Cadenza.exe",
            TimeSpan.FromMilliseconds(123.456),
            789);

        measurement.ToReportLine().Should().Be(
            @"PERF|variant=r2r|metric=startup|elapsed_ms=123.456|working_set_bytes=789|executable=C:\artifact\Cadenza.exe");
    }

    // Owns the temporary paths used to verify performance artifact selection.
    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "CadenzaPerformanceTargetTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
