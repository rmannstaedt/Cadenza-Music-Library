using Microsoft.Extensions.Configuration;
using Cadenza.Application.Options;

namespace Cadenza;

// Binds host imports from both current and legacy settings during the product-name transition.
internal static class CadenzaConfiguration
{
    public const string LegacyImportSectionName = "MusicLibraryImport";

    // Applies legacy options first so explicit current settings take precedence.
    public static void BindImportOptions(IConfiguration configuration, CadenzaImportOptions options)
    {
        configuration.GetSection(LegacyImportSectionName).Bind(options);
        configuration.GetSection(CadenzaImportOptions.SectionName).Bind(options);
    }
}
