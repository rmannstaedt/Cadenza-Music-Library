namespace Cadenza.Application.Filesystem;

// Keeps the persisted root and enabled state available to configuration and journal recovery.
public sealed record AudioStorageBinding(AudioStorageRoot Root, bool IsEnabled);

// Holds an unresolved legacy intake decision until a matching NEW binding has been committed.
public sealed record AudioSourceReview(string Message, string? ExpectedNewPath)
{
    public bool IsResolved(IEnumerable<AudioStorageRoot> roots) => roots.Any(root =>
        root.Role == AudioStorageRootRole.Staging && (ExpectedNewPath is null
            ? AudioGenreStorageCatalog.IsSourceWithoutGenre(root)
            : AudioStorageRootBinding.TryNormalizeAbsolutePath(root.RootPath, out var path)
                && string.Equals(path, ExpectedNewPath, StringComparison.OrdinalIgnoreCase)));
}

// Supplies the verified SQL bindings and any startup issues to the active workspace.
public sealed record AudioSourceStartupState(
    IReadOnlyList<AudioStorageBinding>? CommittedBindings,
    string? FailureMessage = null,
    AudioSourceReview? Review = null)
{
    public IReadOnlyList<AudioStorageRoot> EffectiveRoots { get; } = CommittedBindings?
        .Where(binding => binding.IsEnabled).Select(binding => binding.Root).ToArray() ?? [];
}
