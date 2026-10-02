namespace Cadenza.Application.Models;

public sealed class CadenzaValidationException : Exception
{
    public CadenzaValidationException(IReadOnlyCollection<string> errors)
        : base("The music library data is invalid.")
    {
        Errors = errors;
    }

    public IReadOnlyCollection<string> Errors { get; }
}
