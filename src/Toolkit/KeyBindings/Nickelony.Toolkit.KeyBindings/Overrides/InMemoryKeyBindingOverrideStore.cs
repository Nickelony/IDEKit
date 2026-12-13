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
/// The store keeps a copy of the initial overrides and of each saved snapshot, and hands out copies, so a document
/// that a caller changes afterwards does not change what the next load returns.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host that keeps the overrides in a JSON file takes <c>JsonKeyBindingOverrideStore</c> of
/// <c>Nickelony.Toolkit.Settings.KeyBindings</c> instead.
/// </description>
/// </item>
/// <item>
/// <description>
/// A canceled token ends a call as a canceled task, and the stored snapshot stays as it was, even when the snapshot
/// of a save is malformed. A <see langword="null"/> snapshot still throws first.
/// </description>
/// </item>
/// <item>
/// <description>
/// A call may come from any thread. Each save replaces the whole snapshot with a private copy that nothing changes
/// afterwards, so a read sees a complete document, and two saves at once leave the later one, as the interface allows
/// one save at a time.
/// </description>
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
	/// <exception cref="InvalidDataException">
	/// <paramref name="initialOverrides"/> holds a <see langword="null"/> list, entry, command id, binding, or stroke.
	/// </exception>
	public InMemoryKeyBindingOverrideStore(KeyBindingOverrides? initialOverrides = null)
	{
		if (initialOverrides is null)
		{
			_overrides = new KeyBindingOverrides();
			return;
		}

		KeyBindingOverrideValidation.Validate(initialOverrides);
		_overrides = initialOverrides.Clone();
	}

	/// <summary>Returns the last saved snapshot, or the initial overrides before the first save.</summary>
	/// <returns>A document that the caller owns.</returns>
	/// <remarks>A host that persists the overrides when the session ends reads them here.</remarks>
	public KeyBindingOverrides GetOverrides() => _overrides.Clone();

	/// <inheritdoc/>
	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
	{
		return cancellationToken.IsCancellationRequested
			? Task.FromCanceled<KeyBindingOverrides>(cancellationToken)
			: Task.FromResult(_overrides.Clone());
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// <paramref name="snapshot"/> holds a <see langword="null"/> list, entry, command id, binding, or stroke, and the
	/// token is not canceled.
	/// </exception>
	/// <remarks>The store reports every save as persisted.</remarks>
	public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled<bool>(cancellationToken);

		KeyBindingOverrideValidation.Validate(snapshot);

		_overrides = snapshot.Clone();
		return Task.FromResult(true);
	}
}
