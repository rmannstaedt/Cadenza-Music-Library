namespace Cadenza.Infrastructure.Persistence;

// Persists the catalog's next available display number so deleted numbers remain reserved.
public sealed class CatalogState
{
    public int Id { get; set; }

    public int NextDiscIndex { get; set; }
}
