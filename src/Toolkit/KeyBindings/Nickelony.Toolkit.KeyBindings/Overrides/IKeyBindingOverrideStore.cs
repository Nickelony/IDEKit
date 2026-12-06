namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Loads and persists the key binding overrides applied by a <c>KeyBindingService</c>.</summary>
/// <remarks>
/// The store owns the settings document and the service owns the runtime state,
/// loading once when the service is created and saving on every committed mutation. A throwing <see cref="LoadAsync"/>
/// propagates from <c>KeyBindingService.CreateAsync</c>; a throwing <see cref="SaveAsync"/> propagates
/// to the triggering operation and leaves the runtime unchanged, and a store that writes before throwing can leave
/// the persisted document ahead until the next load. The service never runs two saves at once, so a store needs
/// no locking of its own.
/// Members added after 1.0 arrive as default interface members, so a store that the host wrote keeps compiling.
/// </remarks>
public interface IKeyBindingOverrideStore
{
	/// <summary>Loads the overrides to apply.</summary>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	/// <returns>The overrides to apply; must not be <see langword="null"/> and must be a complete graph.</returns>
	/// <exception cref="InvalidDataException">
	/// The persisted document cannot be read at all, such as a file that is not valid JSON.
	/// </exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// <c>KeyBindingService.CreateAsync</c> propagates the exception, so a host starts from the catalog defaults
	/// with <c>KeyBindingService.Create</c> over an empty document.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <c>IKeyBindingService.ReloadAsync</c> answers <c>KeyBindingOutcome.InvalidOverrides</c>,
	/// which keeps the bindings the service holds.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A store must throw the exception instead of returning an empty document, because an empty document is a valid
	/// one that replaces the bindings.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A store that cannot read its document also refuses the saves that would replace it, because the service saves
	/// the whole document.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken);

	/// <summary>Persists a committed override snapshot.</summary>
	/// <param name="snapshot">The snapshot to persist. The service does not mutate it afterwards.</param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>
	/// <see langword="true"/> when the snapshot was persisted; <see langword="false"/> makes the operation fail
	/// with <c>KeyBindingOutcome.PersistenceFailed</c> and leaves the runtime state unchanged.
	/// </returns>
	/// <remarks>
	/// A canceled token ends the operation as <c>KeyBindingOutcome.Canceled</c> when the store
	/// throws <see cref="OperationCanceledException"/>.
	/// </remarks>
	Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken);
}
