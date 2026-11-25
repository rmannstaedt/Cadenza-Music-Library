using System.Text.Json.Nodes;
using Cadenza.Application.Options;
using Cadenza.Infrastructure.Configuration;

namespace Cadenza;

// Saves workstation audio-storage settings through the verified profile file boundary.
internal sealed class UserConfigurationWriter(UserConfigurationFile file)
{
    // Updates the tier options while preserving unrelated settings in the latest profile file.
    public void SaveAudioStorageOptions(AudioStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        file.Update(root =>
        {
            root[AudioStorageOptions.SectionName] = new JsonObject
            {
                [nameof(AudioStorageOptions.CuratedBasePath)] = options.CuratedBasePath,
                [nameof(AudioStorageOptions.SecondaryBasePath)] = options.SecondaryBasePath,
                [nameof(AudioStorageOptions.StagingBasePath)] = options.StagingBasePath
            };
        });
    }
}
