using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Settings.KeyBindings;

/// <summary>Keeps the key-binding overrides of an application in a JSON settings file that a rejected file protects.</summary>
/// <remarks>
/// A file that cannot be read as an override document loads as no overrides and refuses every save, so the user's edit stays
/// until the user fixes or removes it. A host calls <see cref="Reject"/> when the key-binding service refuses the document it loaded, so the file
/// stays as it is for the same reason. A rejection lasts for the life of the store, and a load that finds one reads nothing and returns no overrides,
/// so the host creates the service again over the same store and it starts with the catalog defaults.
/// </remarks>
public sealed class JsonKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private readonly JsonDocumentStore<KeyBindingOverrides> _store;

	/// <summary>Creates an adapter over a store of the override document.</summary>
	/// <param name="store">The store that reads and replaces the file.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	public JsonKeyBindingOverrideStore(JsonDocumentStore<KeyBindingOverrides> store)
	{
		ArgumentNullException.ThrowIfNull(store);
		_store = store;
	}

	/// <summary>Why the file is rejected, or <see langword="null"/> while the store accepts it.</summary>
	public string? RejectionReason => _store.RejectionReason;

	/// <summary>Creates an adapter over an indented JSON file that is serialized by reflection.</summary>
	/// <param name="filePath">The path of the overrides file. A missing file means no overrides.</param>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is blank or names no local file.</exception>
	/// <remarks>
	/// A host that trims or compiles ahead of time builds the <see cref="JsonDocumentStore{T}"/> over its own metadata instead.
	/// </remarks>
	public static JsonKeyBindingOverrideStore Create(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		var options = new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
		var typeInfo = (JsonTypeInfo<KeyBindingOverrides>)options.GetTypeInfo(typeof(KeyBindingOverrides));

		return new JsonKeyBindingOverrideStore(new JsonDocumentStore<KeyBindingOverrides>(filePath, typeInfo, static () => new KeyBindingOverrides()));
	}

	/// <summary>Rejects the file because the key-binding service refused its overrides, so the file stays as it is.</summary>
	/// <param name="reason">Why the service refused the overrides.</param>
	/// <exception cref="ArgumentException"><paramref name="reason"/> is blank.</exception>
	public void Reject(string reason) => _store.Reject(reason);

	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
	{
		if (_store.RejectionReason is not null)
			return new KeyBindingOverrides();

		JsonDocumentLoadResult<KeyBindingOverrides> load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		return load.Value;
	}

	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		JsonDocumentSaveResult save = await _store.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		return save.Outcome is JsonDocumentSaveOutcome.Saved;
	}
}
