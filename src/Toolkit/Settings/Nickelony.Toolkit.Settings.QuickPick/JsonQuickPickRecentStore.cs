using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.Settings.QuickPick;

/// <summary>
/// Keeps the recently accepted items of a quick pick in a JSON settings file, which the store does not overwrite
/// while the file is rejected.
/// </summary>
/// <remarks>
/// <para>
/// The file holds an object whose members are the mode
/// prefixes and whose values are the item keys, the latest first. A file that cannot be read as that object is refused:
/// <see cref="LoadAsync"/> throws <see cref="InvalidDataException"/> and every save returns <see langword="false"/>,
/// so the user's edit stays until the user fixes or removes it.
/// </para>
/// <para>
/// A file that cannot be opened or read now, such as one that another program holds, makes <see cref="LoadAsync"/> throw the
/// <see cref="IOException"/> or the <see cref="UnauthorizedAccessException"/> of the read, and every save returns
/// <see langword="false"/> until a later load reads the file. A save returns <see langword="false"/> as well when the file
/// changed meanwhile or when its final replace has an unknown effect, and it throws <see cref="OperationCanceledException"/>
/// for a canceled token.
/// </para>
/// </remarks>
public sealed class JsonQuickPickRecentStore : IQuickPickRecentStore
{
	private readonly JsonSettingsStore<Dictionary<string, List<string>>> _store;

	/// <summary>Creates an adapter over a store of the recent-items document.</summary>
	/// <param name="store">The store that reads and replaces the file.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	public JsonQuickPickRecentStore(JsonSettingsStore<Dictionary<string, List<string>>> store)
	{
		ArgumentNullException.ThrowIfNull(store);
		_store = store;
	}

	/// <summary>Why the file is rejected, or <see langword="null"/> while the store accepts it.</summary>
	public string? RejectionReason => _store.RejectionReason;

	/// <summary>Creates an adapter over an indented JSON file that is serialized by reflection.</summary>
	/// <param name="filePath">The path of the file. A missing file means no recent items.</param>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is blank or names no local file.</exception>
	/// <remarks>
	/// A host that trims or compiles ahead of time builds the <see cref="JsonSettingsStore{T}"/>
	/// over its own metadata instead.
	/// </remarks>
	public static JsonQuickPickRecentStore Create(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		var options = new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
		var typeInfo = (JsonTypeInfo<Dictionary<string, List<string>>>)options.GetTypeInfo(typeof(Dictionary<string, List<string>>));

		return new JsonQuickPickRecentStore(new JsonSettingsStore<Dictionary<string, List<string>>>(filePath, typeInfo, static () => []));
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidDataException">The file cannot be read as a recent-items document.</exception>
	/// <exception cref="IOException">The file cannot be opened or read now.</exception>
	/// <exception cref="UnauthorizedAccessException">The process lacks the access to the file.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken)
	{
		JsonSettingsLoadResult<Dictionary<string, List<string>>> load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		switch (load.Outcome)
		{
			case JsonSettingsLoadOutcome.Rejected:
				throw new InvalidDataException(load.RejectionReason, load.Exception);

			case JsonSettingsLoadOutcome.Failed when load.Exception is { } failure:
				ExceptionDispatchInfo.Throw(failure);
				break;
		}

		return load.Value.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="keysByPrefix"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(keysByPrefix);

		var document = keysByPrefix.ToDictionary(pair => pair.Key, pair => pair.Value.ToList());

		JsonSettingsSaveResult save = await _store.SaveAsync(document, cancellationToken).ConfigureAwait(false);

		// A token canceled after the file was written leaves a save that took effect, so only the outcome of a canceled save throws.
		if (save.Outcome is JsonSettingsSaveOutcome.Canceled)
			throw new OperationCanceledException(cancellationToken);

		return save.Outcome is JsonSettingsSaveOutcome.Saved or JsonSettingsSaveOutcome.Merged;
	}
}
