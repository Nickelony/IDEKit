namespace Nickelony.Toolkit.QuickPick;

/// <summary>Keeps the recent items of a quick pick in memory for the life of the process, for a host that has no file to keep them in.</summary>
/// <remarks>
/// <para>
/// The store starts empty and forgets everything when the process ends. It keeps a copy of each saved document, so a
/// document that the caller changes afterwards does not change what the next load returns.
/// </para>
/// <para>
/// A controller loads the store once, when it is created, so a controller created later starts with what the earlier
/// ones saved. Two controllers that live at the same time each keep their own list, and the later save replaces the
/// earlier one.
/// </para>
/// <para>
/// A call may come from any thread. Each save replaces the whole document with a private copy that nothing changes
/// afterwards, so a load sees a complete document.
/// </para>
/// <para>
/// A host that keeps the items between runs implements <see cref="IQuickPickRecentStore"/> over its own storage.
/// </para>
/// </remarks>
public sealed class InMemoryQuickPickRecentStore : IQuickPickRecentStore
{
	private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> s_empty = new Dictionary<string, IReadOnlyList<string>>();

	private volatile IReadOnlyDictionary<string, IReadOnlyList<string>> _keysByPrefix = s_empty;

	/// <inheritdoc/>
	public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken) =>
		Task.FromResult(_keysByPrefix);

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="keysByPrefix"/> is <see langword="null"/>.</exception>
	public Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(keysByPrefix);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled<bool>(cancellationToken);

		_keysByPrefix = keysByPrefix.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)[.. pair.Value], StringComparer.Ordinal);

		return Task.FromResult(true);
	}
}
