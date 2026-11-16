namespace Nickelony.Toolkit.KeyBindings;

/// <summary>The key bindings of one command: its id, who may remap it, its default chords and its context.</summary>
/// <remarks>
/// <see cref="Context"/> is declared here rather than persisted: an override stores chords for a command id,
/// so a command's context travels with the catalog and never with user data.
/// </remarks>
public sealed class KeyBindingDescriptor
{
	private IReadOnlyList<string> _formerCommandIds = [];

	/// <param name="commandId">
	/// The stable id of the command, which persisted overrides name and which compares ordinally.
	/// </param>
	/// <param name="remappingPolicy">The policy that controls who may change the command's bindings.</param>
	/// <param name="defaultBindings">The default bindings defined by the application.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="defaultBindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="commandId"/> is empty or whitespace-only,
	/// <paramref name="defaultBindings"/> contains an uninitialized chord or repeats a chord,
	/// or <paramref name="remappingPolicy"/> is not a defined policy value.
	/// </exception>
	public KeyBindingDescriptor(string commandId, KeyBindingRemappingPolicy remappingPolicy, params KeyChord[] defaultBindings)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(commandId);
		ArgumentNullException.ThrowIfNull(defaultBindings);

		if (!Enum.IsDefined<KeyBindingRemappingPolicy>(remappingPolicy))
			throw new ArgumentException("The remapping policy must be a defined value.", nameof(remappingPolicy));

		foreach (KeyChord binding in defaultBindings)
		{
			if (!binding.IsInitialized)
				throw new ArgumentException("Default bindings must use initialized chords.", nameof(defaultBindings));
		}

		if (defaultBindings.Distinct().Count() != defaultBindings.Length)
			throw new ArgumentException("Default bindings must not repeat a chord.", nameof(defaultBindings));

		CommandId = commandId;
		RemappingPolicy = remappingPolicy;

		// The bindings are copied so later mutation of the caller's array cannot alter the descriptor.
		DefaultBindings = Array.AsReadOnly<KeyChord>([.. defaultBindings]);
	}

	/// <summary>The id of the command, which a persisted override entry names and which compares ordinally.</summary>
	public string CommandId { get; }

	/// <summary>The policy that controls who may change the command's bindings.</summary>
	public KeyBindingRemappingPolicy RemappingPolicy { get; }

	/// <summary>The default chords used when no override applies.</summary>
	public IReadOnlyList<KeyChord> DefaultBindings { get; }

	/// <summary>
	/// The ids the command had before, so the overrides a user saved under one of them still bind the command.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value holds an id that is empty or whitespace-only,
	/// equals <see cref="CommandId"/> or repeats another.
	/// </exception>
	/// <remarks>
	/// The service reads the override entry of a former id as the entry of <see cref="CommandId"/>
	/// when it loads the overrides, and the next save writes it under the current id. When a document holds an entry
	/// for the current id and one for a former id, the current id wins, and among former ids the first one listed.
	/// <see cref="KeyBindingCatalog"/> refuses a former id that is the id or a former id of another command.
	/// </remarks>
	public IReadOnlyList<string> FormerCommandIds
	{
		get => _formerCommandIds;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			var seen = new HashSet<string>(StringComparer.Ordinal) { CommandId };

			foreach (string formerId in value)
			{
				if (string.IsNullOrWhiteSpace(formerId) || !seen.Add(formerId))
				{
					throw new ArgumentException(
						$"A former id of the command '{CommandId}' must be non-empty and differ from the id and the other former ids.",
						nameof(value)
					);
				}
			}

			_formerCommandIds = Array.AsReadOnly([.. value]);
		}
	}

	/// <summary>
	/// The context token this command's bindings belong to, or <see langword="null"/> when they are always active.
	/// </summary>
	/// <remarks>
	/// A context token names a mutually exclusive host state, such as an editor view mode; the host publishes
	/// the active token when it dispatches a stroke, and only that context's bindings and the always-active
	/// <see langword="null"/> context resolve. <see cref="KeyBindingCatalog"/> rejects an empty or whitespace-only
	/// token instead of normalizing it, because a normalized token would never match what the host publishes.
	/// </remarks>
	public string? Context { get; init; }
}
