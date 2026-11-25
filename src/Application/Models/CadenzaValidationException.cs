namespace Cadenza.Application.Models;

// Carries actionable catalog validation messages from Application to the editor.
public sealed class CadenzaValidationException : Exception
{
    // Preserves the detailed validation messages so the editor can display each rejected rule.
    public CadenzaValidationException(IReadOnlyCollection<string> errors)
        : base("The music library data is invalid.")
    {
        Errors = errors;
    }

    public IReadOnlyCollection<string> Errors { get; }
}
