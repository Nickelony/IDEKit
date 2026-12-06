using System.Text.Json.Nodes;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Settings;

/// <summary>Optional behavior of a <see cref="JsonSettingsStore{T}"/>.</summary>
public sealed record JsonSettingsStoreOptions
{
	private IReadOnlyList<Action<JsonObject>> _upgrades = [];
	private IReadOnlyList<Action<JsonObject>> _readSteps = [];
	private string _versionPropertyName = "version";
	private IReadOnlyList<string> _setValuedProperties = [];
	private JsonSettingsMismatchPolicy _mismatchPolicy;
	private JsonSettingsConflictPolicy _conflictPolicy;

	/// <summary>The options that keep every default of the store.</summary>
	public static JsonSettingsStoreOptions Default { get; } = new();

	/// <summary>
	/// The dispatcher that raises <see cref="JsonSettingsStore{T}.Changed"/>, or <see langword="null"/> to raise
	/// it on the thread that completed the load or the save that replaced the document.
	/// </summary>
	/// <remarks>
	/// A host that reloads from a file watcher passes the dispatcher of its UI, so a handler touches the UI
	/// on its own thread. The store posts the event, and a handler that throws is contained and reported to
	/// <c>reportFault</c> of the store, so it does not reach the unhandled-exception path of the dispatcher.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>
	/// The steps that bring a file written by an older build up to the document of this build;
	/// the default is none, which writes no version.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value or one of its steps is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The step at index <c>n</c> takes the JSON object of a document from version
	/// <c>n</c> to version <c>n + 1</c>, and the first step takes a file that was written before it carried a version.
	/// The version of this build is the number of steps, and the store writes it as the first property
	/// of the file. A step reports a file it cannot upgrade by throwing a <see cref="System.Text.Json.JsonException"/>,
	/// an <see cref="InvalidOperationException"/>, an <see cref="ArgumentException"/>, a <see cref="FormatException"/>,
	/// an <see cref="InvalidCastException"/> or a <see cref="NotSupportedException"/>, and the file is then rejected.
	/// </para>
	/// <para>
	/// The document type declares no member named <see cref="VersionPropertyName"/>.
	/// A file written by a build with more steps is rejected under <see cref="JsonSettingsConflictPolicy.Refuse"/>
	/// and read under <see cref="JsonSettingsConflictPolicy.Merge"/>, which keeps its version.
	/// </para>
	/// </remarks>
	public IReadOnlyList<Action<JsonObject>> Upgrades
	{
		get => _upgrades;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			Action<JsonObject>[] steps = [.. value];

			if (Array.IndexOf(steps, null) >= 0)
				throw new ArgumentNullException(nameof(Upgrades), "An upgrade step is null.");

			_upgrades = steps;
		}
	}

	/// <summary>
	/// The steps that reshape the JSON object of every file the store reads, whatever its version, before the document
	/// type reads it; the default is none.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value or one of its steps is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A step changes the object in place, such as the kind of a value that the document type reads another way, and
	/// the steps run in order after the <see cref="Upgrades"/> and on every load and every read of the file for a
	/// merge. Unlike an upgrade step, a read step decides from the file itself whether it has work to do, so a
	/// document that carries its own version member uses it.
	/// </para>
	/// <para>
	/// A step reports a file it cannot reshape by throwing one of the exceptions that
	/// <see cref="Upgrades"/> lists, and the file is then rejected. A save writes the document as the type serializes
	/// it, so a read step never touches what the store writes.
	/// </para>
	/// </remarks>
	public IReadOnlyList<Action<JsonObject>> ReadSteps
	{
		get => _readSteps;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			Action<JsonObject>[] steps = [.. value];

			if (Array.IndexOf(steps, null) >= 0)
				throw new ArgumentNullException(nameof(ReadSteps), "A read step is null.");

			_readSteps = steps;
		}
	}

	/// <summary>
	/// The name of the property that holds the version of the document; the default is <c>version</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The value is blank.</exception>
	/// <remarks>
	/// The name is compared as the file spells it, so a store over a serializer with a naming policy sets the name
	/// that policy gives.
	/// </remarks>
	public string VersionPropertyName
	{
		get => _versionPropertyName;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_versionPropertyName = value;
		}
	}

	/// <summary>
	/// What a load does with a property whose value its member cannot take;
	/// the default is <see cref="JsonSettingsMismatchPolicy.Reject"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a member of <see cref="JsonSettingsMismatchPolicy"/>.
	/// </exception>
	public JsonSettingsMismatchPolicy MismatchPolicy
	{
		get => _mismatchPolicy;
		init =>
			_mismatchPolicy = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(MismatchPolicy), value, "The mismatch policy is not defined.");
	}

	/// <summary>
	/// What a save does with a file that changed since the store
	/// last saw it; the default is <see cref="JsonSettingsConflictPolicy.Refuse"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a member of <see cref="JsonSettingsConflictPolicy"/>.
	/// </exception>
	/// <remarks>
	/// The document type serializes to a JSON object under <see cref="JsonSettingsConflictPolicy.Merge"/>.
	/// </remarks>
	public JsonSettingsConflictPolicy ConflictPolicy
	{
		get => _conflictPolicy;
		init =>
			_conflictPolicy = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(ConflictPolicy), value, "The conflict policy is not defined.");
	}

	/// <summary>
	/// The names of the top-level properties, as the file spells them, whose lists are sets: in no order
	/// and without repeats; defaults to an empty list.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
	/// <remarks>
	/// <see cref="JsonSettingsConflictPolicy.Merge"/> merges such a list by what each side added and took away,
	/// so a member that another process added meanwhile stays. Any other list is one value, which the side that changed
	/// it supplies whole, because its order may matter.
	/// </remarks>
	public IReadOnlyList<string> SetValuedProperties
	{
		get => _setValuedProperties;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			string[] names = [.. value];

			if (Array.IndexOf(names, null) >= 0)
				throw new ArgumentNullException(nameof(SetValuedProperties), "A set-valued property name is null.");

			_setValuedProperties = names;
		}
	}
}
