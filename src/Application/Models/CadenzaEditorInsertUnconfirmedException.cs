namespace Cadenza.Application.Models;

// Tells the editor to keep the same pending insert identity and draft for a safe retry.
public sealed class CadenzaEditorInsertUnconfirmedException(Exception innerException)
    : Exception("Cadenza could not confirm whether the new entry was saved. Save again to check and retry the same entry.", innerException);
