namespace MusicLibrary.Application.Models;

public sealed record AudioLocationPublicationResult(bool Succeeded, string? WarningMessage)
{
    public static AudioLocationPublicationResult Success { get; } = new(true, null);

    public static AudioLocationPublicationResult Warning(string message) => new(false, message);
}

public sealed class AudioLocationPublicationWarningEventArgs(string message) : EventArgs
{
    public string Message { get; } = message;
}
