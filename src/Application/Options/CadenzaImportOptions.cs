namespace Cadenza.Application.Options;

// Controls when startup may seed an empty catalog or run an explicit replacement import.
public sealed class CadenzaImportOptions
{
    public const string SectionName = "CadenzaImport";

    public bool ImportOnStartupWhenDatabaseIsEmpty { get; set; } = true;

    public bool ReplaceDatabaseFromCsvOnStartup { get; set; }
}
