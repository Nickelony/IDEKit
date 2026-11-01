namespace Nickelony.Toolkit.KeyBindings;

/// <summary>A command's catalog entry.</summary>
/// <remarks>
/// <see cref="Context"/> is declared here rather than persisted: an override stores chords for a command id, so a command's context
/// travels with the catalog and never with user data.
/// </remarks>
public sealed class CommandDescriptor
{
	/// <param name="commandId">The stable id of the command, which persisted overrides name and which compares ordinally.</param>
	/// <param name="remappingPolicy">The policy that controls who may change the command's bindings.</param>
	/// <param name="defaultBindings">The default bindings defined by the application.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> or <paramref name="defaultBindings"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="commandId"/> is empty or whitespace-only, <paramref name="defaultBindings"/> contains an uninitialized chord
	/// or repeats a chord, or <paramref name="remappingPolicy"/> is not a defined policy value.
	/// </exception>
	public CommandDescriptor(string commandId, CommandRemappingPolicy remappingPolicy, params KeyChord[] defaultBindings)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(commandId);
		ArgumentNullException.ThrowIfNull(defaultBindings);

		if (!Enum.IsDefined<CommandRemappingPolicy>(remappingPolicy))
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
	public CommandRemappingPolicy RemappingPolicy { get; }

	/// <summary>The default chords used when no override applies.</summary>
	public IReadOnlyList<KeyChord> DefaultBindings { get; }

	/// <summary>The context token this command's bindings belong to, or <see langword="null"/> when they are always active.</summary>
	/// <remarks>
	/// A context token names a mutually exclusive host state, such as an editor view mode; the host publishes
	/// the active token when it dispatches a stroke, and only that context's bindings and the always-active <see langword="null"/> context resolve.
	/// <see cref="CommandCatalog"/> rejects an empty or whitespace-only token instead of normalizing it, because a normalized token
	/// would never match what the host publishes.
	/// </remarks>
	public string? Context { get; init; }

	/// <summary>The human-readable name of the command, or <see langword="null"/> when a command list shows its <see cref="CommandId"/>.</summary>
	/// <remarks>
	/// The title is display text for a command palette, a menu or a tooltip, so it is not persisted and takes no part in binding resolution.
	/// <see cref="CommandCatalog"/> rejects an empty or whitespace-only title.
	/// </remarks>
	public string? Title { get; init; }

	/// <summary>The group a command list shows the command under, such as <c>File</c>, or <see langword="null"/> when it has none.</summary>
	/// <remarks>
	/// <see cref="CommandCatalog"/> rejects an empty or whitespace-only category.
	/// </remarks>
	public string? Category { get; init; }
}
