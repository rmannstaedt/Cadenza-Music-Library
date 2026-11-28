using System.Globalization;

namespace Cadenza.Tests;

// Identifies the executable and variant a performance run is measuring.
internal sealed record PerformanceArtifactTarget(
    string Variant,
    string ExecutablePath,
    bool IsExplicit)
{
    public const string ExecutablePathEnvironmentVariable = "CADENZA_PERFORMANCE_APP_PATH";
    public const string VariantEnvironmentVariable = "CADENZA_PERFORMANCE_VARIANT";

    // Validates an explicitly selected publish artifact or resolves the default test output.
    public static PerformanceArtifactTarget Resolve(
        string baseDirectory,
        string? executableOverride,
        string? variantOverride)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        var isExplicit = !string.IsNullOrWhiteSpace(executableOverride);
        var executablePath = isExplicit
            ? Path.GetFullPath(executableOverride!)
            : Path.Combine(Path.GetFullPath(baseDirectory), "Cadenza.exe");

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

// Carries one startup or interaction timing with artifact identity and working set for comparison.
internal sealed record PerformanceMeasurement(
    string Variant,
    string Metric,
    string ExecutablePath,
    TimeSpan Elapsed,
    long WorkingSetBytes)
{
    // Formats a stable measurement line for logs from successive artifact runs.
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
