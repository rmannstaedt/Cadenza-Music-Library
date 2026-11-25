namespace Cadenza.Application.Models;

// Keeps the post-commit snapshot refresh outcome independent of the catalog operation's success.
public sealed record AudioLocationPublicationResult(bool Succeeded, string? WarningMessage)
{
    public static AudioLocationPublicationResult Success { get; } = new(true, null);

    // Creates a publication warning the UI can surface after the underlying operation has committed.
    public static AudioLocationPublicationResult Warning(string message) => new(false, message);
}

// Carries a refresh warning to subscribers that display application-wide catalog diagnostics.
public sealed class AudioLocationPublicationWarningEventArgs(string message) : EventArgs
{
    public string Message { get; } = message;
}
