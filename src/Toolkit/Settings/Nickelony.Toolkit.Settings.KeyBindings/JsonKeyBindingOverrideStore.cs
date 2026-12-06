using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Toolkit.Settings.KeyBindings;

/// <summary>
/// Keeps the key-binding overrides of an application in a JSON settings file, which the store does not overwrite
/// while the file is rejected.
/// </summary>
/// <remarks>
/// <para>
/// A file that cannot be read
/// as an override document is refused: <see cref="LoadAsync"/> throws <see cref="InvalidDataException"/>,
/// so <see cref="KeyBindingService.CreateAsync"/> propagates it, and <see cref="IKeyBindingService.ReloadAsync"/> answers
/// <see cref="KeyBindingOutcome.InvalidOverrides"/> and keeps its bindings. The store refuses every save until a load
/// reads the file, so the edit stays until the user fixes or removes it.
/// </para>
/// <para>
/// A file that cannot be opened or read now, such as one that another program holds, makes <see cref="LoadAsync"/> throw the
/// <see cref="IOException"/> or the <see cref="UnauthorizedAccessException"/> of the read, so <c>CreateAsync</c> and
/// <c>ReloadAsync</c> propagate it, and every save returns <see langword="false"/> until a later load reads the file.
/// </para>
/// <para>
/// A host calls <see cref="Reject"/> after the service refused a document, or to start over a file
/// it cannot read, so the file stays unchanged and a load returns no overrides without reading it. The rejection lasts
/// for the life of the store: the host creates the service again over the same store,
/// with <see cref="KeyBindingService.Create"/> over an empty document, to start with the catalog defaults,
/// and creates a new store once the user fixes the file.
/// </para>
/// </remarks>
public sealed class JsonKeyBindingOverrideStore : IKeyBindingOverrideStore
{
	private readonly JsonSettingsStore<KeyBindingOverrides> _store;
	private volatile bool _hostRejected;

	/// <summary>Creates an adapter over a store of the override document.</summary>
	/// <param name="store">The store that reads and replaces the file.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	public JsonKeyBindingOverrideStore(JsonSettingsStore<KeyBindingOverrides> store)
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
	/// A host that trims or compiles ahead of time builds the <see cref="JsonSettingsStore{T}"/>
	/// over its own metadata instead.
	/// </remarks>
	public static JsonKeyBindingOverrideStore Create(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		var options = new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
		var typeInfo = (JsonTypeInfo<KeyBindingOverrides>)options.GetTypeInfo(typeof(KeyBindingOverrides));

		return new JsonKeyBindingOverrideStore(
			new JsonSettingsStore<KeyBindingOverrides>(filePath, typeInfo, static () => new KeyBindingOverrides())
		);
	}

	/// <summary>
	/// Rejects the file because the key-binding service refused its overrides, so the file stays as it is.
	/// </summary>
	/// <param name="reason">Why the service refused the overrides.</param>
	/// <exception cref="ArgumentException"><paramref name="reason"/> is blank.</exception>
	public void Reject(string reason)
	{
		_store.Reject(reason);
		_hostRejected = true;
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidDataException">
	/// The file cannot be read as an override document, and <see cref="Reject"/> has not been called.
	/// </exception>
	/// <exception cref="IOException">The file cannot be opened or read now, and <see cref="Reject"/> has not been called.</exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The process lacks the access to the file, and <see cref="Reject"/> has not been called.
	/// </exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
	{
		if (_hostRejected)
			return new KeyBindingOverrides();

		JsonSettingsLoadResult<KeyBindingOverrides> load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		switch (load.Outcome)
		{
			case JsonSettingsLoadOutcome.Rejected:
				throw new InvalidDataException(load.RejectionReason, load.Exception);

			case JsonSettingsLoadOutcome.Failed when load.Exception is { } failure:
				ExceptionDispatchInfo.Throw(failure);
				break;
		}

		return load.Value;
	}

	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		JsonSettingsSaveResult save = await _store.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		return save.Outcome is JsonSettingsSaveOutcome.Saved or JsonSettingsSaveOutcome.Merged;
	}
}
