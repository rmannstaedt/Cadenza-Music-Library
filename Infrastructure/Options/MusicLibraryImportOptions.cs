namespace MusicLibrary.Infrastructure.Options;

public sealed class MusicLibraryImportOptions
{
    public const string SectionName = "MusicLibraryImport";

    public bool ImportOnStartupWhenDatabaseIsEmpty { get; set; } = true;

    public bool ReplaceDatabaseFromCsvOnStartup { get; set; }

    public string SourceCsvPath { get; set; } = "datasources\\music-export.csv";
}
