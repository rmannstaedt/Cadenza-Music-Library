namespace MusicLibrary.Application.Models;

public sealed class MusicLibraryValidationException : Exception
{
    public MusicLibraryValidationException(IReadOnlyCollection<string> errors)
        : base("The music library data is invalid.")
    {
        Errors = errors;
    }

    public IReadOnlyCollection<string> Errors { get; }
}
