namespace Cadenza.Application.Models;

public sealed class CadenzaEditorInsertUnconfirmedException(Exception innerException)
    : Exception("Cadenza could not confirm whether the new entry was saved. Save again to check and retry the same entry.", innerException);
