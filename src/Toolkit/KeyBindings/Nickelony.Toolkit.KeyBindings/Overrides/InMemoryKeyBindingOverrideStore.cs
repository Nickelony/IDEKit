namespace Nickelony.Toolkit.KeyBindings;

/// <summary>An overrides store that keeps the last saved snapshot in memory, so nothing outlives the process.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="LoadAsync"/> returns the last saved snapshot, so <c>IKeyBindingService.ReloadAsync</c> keeps the
/// bindings of the session.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host that keeps the overrides in a JSON file takes <c>JsonKeyBindingOverrideStore</c> of
/// <c>Nickelony.Toolkit.Settings.KeyBindings</c> instead.
/// </description>
/// </item>
/// <item>
/// <description>A canceled token ends a call as a canceled task, and the stored snapshot stays as it was.</description>
/// </item>
/// </list>
/// </remarks>
public sealed class InMemoryKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private volatile KeyBindingOverrides _overrides;

	/// <summary>Creates a store that holds <paramref name="initialOverrides"/> until the first save.</summary>
	/// <param name="initialOverrides">
	/// The overrides the first load returns, or <see langword="null"/> for an empty document, which starts every
	/// command from the defaults of its catalog.
	/// </param>
	public InMemoryKeyBindingOverrideStore(KeyBindingOverrides? initialOverrides = null)
	{
		_overrides = initialOverrides ?? new KeyBindingOverrides();
	}

	/// <summary>The last saved snapshot, or the initial overrides before the first save.</summary>
	/// <remarks>A host that persists the overrides when the session ends reads them here.</remarks>
	public KeyBindingOverrides Overrides => _overrides;

	/// <inheritdoc/>
	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
	{
		return cancellationToken.IsCancellationRequested
			? Task.FromCanceled<KeyBindingOverrides>(cancellationToken)
			: Task.FromResult(_overrides);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>The store keeps the snapshot itself and reports every save as persisted.</remarks>
	public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled<bool>(cancellationToken);

		_overrides = snapshot;
		return Task.FromResult(true);
	}
}
