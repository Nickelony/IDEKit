using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// A document of the version before the names stores the modifiers of a stroke as a JSON number, which the document
/// type does not read as text. The store made by <see cref="Create(string)"/> or <see cref="Create(string, JsonTypeInfo{KeyBindingOverrides})"/>
/// writes such a number as text before the document type reads it, and the service reads that text as the flags
/// it names. A store a host builds over its own <see cref="JsonSettingsStore{T}"/> does not, so it refuses such a
/// document whole.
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
	/// A host that trims or compiles ahead of time passes its own metadata to
	/// <see cref="Create(string, JsonTypeInfo{KeyBindingOverrides})"/> instead.
	/// </remarks>
	public static JsonKeyBindingOverrideStore Create(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		var options = new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

		return Create(filePath, (JsonTypeInfo<KeyBindingOverrides>)options.GetTypeInfo(typeof(KeyBindingOverrides)));
	}

	/// <summary>Creates an adapter over a JSON file that is serialized by the metadata of a host.</summary>
	/// <param name="filePath">The path of the overrides file. A missing file means no overrides.</param>
	/// <param name="typeInfo">
	/// The metadata of <see cref="KeyBindingOverrides"/>, such as the one a source-generated context of the host holds.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> or <paramref name="typeInfo"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is blank or names no local file.</exception>
	/// <remarks>
	/// The metadata needs no converter for the modifiers of a stroke, so a context generated in the host's assembly
	/// reads and writes the document, and the store reads a document of the version before the names as
	/// <see cref="Create(string)"/> does.
	/// </remarks>
	public static JsonKeyBindingOverrideStore Create(string filePath, JsonTypeInfo<KeyBindingOverrides> typeInfo)
	{
		ArgumentNullException.ThrowIfNull(filePath);
		ArgumentNullException.ThrowIfNull(typeInfo);

		var options = new JsonSettingsStoreOptions { ReadSteps = [WriteFlagNumbersAsText] };

		return new JsonKeyBindingOverrideStore(
			new JsonSettingsStore<KeyBindingOverrides>(filePath, typeInfo, static () => new KeyBindingOverrides(), options: options)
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

		// A token canceled after the file was written leaves a save that took effect, so only the outcome of a canceled save throws.
		if (save.Outcome is JsonSettingsSaveOutcome.Canceled)
			throw new OperationCanceledException(cancellationToken);

		return save.Outcome is JsonSettingsSaveOutcome.Saved or JsonSettingsSaveOutcome.Merged;
	}

	// The text member of a stroke cannot take a JSON number, so a document of the version before the names is reshaped before it is read: each
	// number becomes the text of its digits, which the service reads as the flags of that version.
	private static void WriteFlagNumbersAsText(JsonObject document)
	{
		// "version" is the JSON name of KeyBindingOverrides.Version.
		if (!document.TryGetPropertyValue("version", out JsonNode? version) || version is not JsonValue value || !value.TryGetValue(out int number))
			return;

		if (number == KeyBindingOverrides.CurrentVersion - 1)
			WriteNumbersAsText(document);
	}

	private static void WriteNumbersAsText(JsonNode node)
	{
		switch (node)
		{
			case JsonObject jsonObject:
				foreach ((string name, JsonNode? child) in jsonObject.ToArray())
				{
					if (child is JsonValue number && number.GetValueKind() is JsonValueKind.Number && name.Equals("modifiers", StringComparison.OrdinalIgnoreCase))
						jsonObject[name] = JsonValue.Create(number.ToJsonString());
					else if (child is not null)
						WriteNumbersAsText(child);
				}

				break;

			case JsonArray jsonArray:
				foreach (JsonNode? child in jsonArray)
				{
					if (child is not null)
						WriteNumbersAsText(child);
				}

				break;
		}
	}
}
