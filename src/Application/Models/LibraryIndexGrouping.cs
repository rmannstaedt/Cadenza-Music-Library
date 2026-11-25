namespace Cadenza.Application.Models;

// Carries the group keys shared by Music index projection and saved display-order calculation.
public sealed record LibraryIndexGrouping(
    string Category,
    string? Subcategory);
