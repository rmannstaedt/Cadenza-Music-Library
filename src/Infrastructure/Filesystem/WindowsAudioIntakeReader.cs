using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Filesystem;

// Reads only the intake directory under the configured NEW base.
public sealed class WindowsAudioIntakeReader(string? stagingBasePath) : IAudioIntakeReader
{
    private static readonly EnumerationOptions RecursiveEnumeration = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
        MatchCasing = MatchCasing.CaseInsensitive
    };

    // Reads the configured intake off the caller's thread for the shared session snapshot.
    public Task<AudioIntakeState> ReadAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private AudioIntakeState Read(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(stagingBasePath))
        {
            return new(AudioIntakeStatus.Disabled, null, []);
        }

        var root = Path.GetFullPath(Path.Combine(stagingBasePath, "-incoming-"));
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(root);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new AudioIntakeState(
                Directory.Exists(stagingBasePath) ? AudioIntakeStatus.Available : AudioIntakeStatus.Unavailable,
                root,
                []);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new(AudioIntakeStatus.Unavailable, root, []);
        }

        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
        {
            return new(AudioIntakeStatus.Unavailable, root, []);
        }

        try
        {
            var files = new List<string>();
            foreach (var path in Directory.EnumerateFiles(root, "*.flac", RecursiveEnumeration))
            {
                cancellationToken.ThrowIfCancellationRequested();
                files.Add(Path.GetRelativePath(root, path));
            }

            return new(AudioIntakeStatus.Available, root, files.AsReadOnly());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new(AudioIntakeStatus.Unavailable, root, []);
        }
    }
}
