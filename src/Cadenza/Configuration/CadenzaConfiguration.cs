using Microsoft.Extensions.Configuration;
using Cadenza.Application.Options;

namespace Cadenza;

internal static class CadenzaConfiguration
{
    public const string LegacyImportSectionName = "MusicLibraryImport";

    public static void BindImportOptions(IConfiguration configuration, CadenzaImportOptions options)
    {
        configuration.GetSection(LegacyImportSectionName).Bind(options);
        configuration.GetSection(CadenzaImportOptions.SectionName).Bind(options);
    }
}
