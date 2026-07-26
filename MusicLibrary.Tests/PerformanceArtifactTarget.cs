using System.Globalization;

namespace MusicLibrary.Tests;

internal sealed record PerformanceArtifactTarget(
    string Variant,
    string ExecutablePath,
    bool IsExplicit)
{
    public const string ExecutablePathEnvironmentVariable = "MUSICLIBRARY_PERFORMANCE_APP_PATH";
    public const string VariantEnvironmentVariable = "MUSICLIBRARY_PERFORMANCE_VARIANT";

    public static PerformanceArtifactTarget Resolve(
        string baseDirectory,
        string? executableOverride,
        string? variantOverride)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        var isExplicit = !string.IsNullOrWhiteSpace(executableOverride);
        var executablePath = isExplicit
            ? Path.GetFullPath(executableOverride!)
            : Path.Combine(Path.GetFullPath(baseDirectory), "MusicLibrary.exe");

        if (!string.Equals(Path.GetExtension(executablePath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The performance application path must name a Windows executable: {executablePath}");
        }

        if (!File.Exists(executablePath))
        {
            throw new FileNotFoundException(
                $"The performance application executable does not exist: {executablePath}",
                executablePath);
        }

        var variant = string.IsNullOrWhiteSpace(variantOverride)
            ? isExplicit ? "explicit-artifact" : "test-output"
            : variantOverride.Trim();

        if (variant.Any(character =>
            !char.IsLetterOrDigit(character)
            && character is not '-' and not '_' and not '.'))
        {
            throw new InvalidOperationException(
                "The performance variant may contain only letters, digits, hyphens, underscores, and periods.");
        }

        return new PerformanceArtifactTarget(variant, executablePath, isExplicit);
    }
}

internal sealed record PerformanceMeasurement(
    string Variant,
    string Metric,
    string ExecutablePath,
    TimeSpan Elapsed,
    long WorkingSetBytes)
{
    public string ToReportLine()
    {
        return string.Join(
            "|",
            "PERF",
            $"variant={Variant}",
            $"metric={Metric}",
            $"elapsed_ms={Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture)}",
            $"working_set_bytes={WorkingSetBytes.ToString(CultureInfo.InvariantCulture)}",
            $"executable={ExecutablePath}");
    }
}
