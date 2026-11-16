namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Carries what an asynchronous load of stored bookmarks produced.</summary>
/// <param name="Succeeded">
/// <see langword="true"/> when the load produced a result, which can be an empty list when nothing was stored;
/// <see langword="false"/> when the load could not be performed, as <see cref="IBookmarkStore.TryLoad"/> reports
/// with its return value.
/// </param>
/// <param name="LineNumbers">The stored one-based line numbers; empty when none were stored or the load failed.</param>
public readonly record struct BookmarkLoadResult(bool Succeeded, IReadOnlyList<int> LineNumbers);
