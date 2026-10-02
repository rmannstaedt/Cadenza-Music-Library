namespace Cadenza.Application.Options;

public sealed class CadenzaImportOptions
{
    public const string SectionName = "CadenzaImport";

    public bool ImportOnStartupWhenDatabaseIsEmpty { get; set; } = true;

    public bool ReplaceDatabaseFromCsvOnStartup { get; set; }
}
