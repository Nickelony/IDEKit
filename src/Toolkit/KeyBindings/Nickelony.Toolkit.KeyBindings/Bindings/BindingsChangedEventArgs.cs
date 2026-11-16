namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Carries the data of the <see cref="IKeyBindingService.BindingsChanged"/> notification.</summary>
/// <remarks>
/// A change either names one command or reports that other commands could have changed
/// too, as a <see cref="IKeyBindingService.ResetAllAsync"/> does, and as an <see cref="IKeyBindingService.ApplyAsync"/>
/// or a <see cref="IKeyBindingService.ResetAsync"/> does when another command dispatches different bindings afterwards.
/// <see cref="AffectsAllCommands"/> distinguishes the two, so a host never infers it from <see cref="CommandId"/>.
/// </remarks>
public sealed class BindingsChangedEventArgs : EventArgs
{
	/// <param name="commandId">
	/// The id of the command whose bindings changed,
	/// or <see langword="null"/> when <paramref name="affectsAllCommands"/> is <see langword="true"/>.
	/// </param>
	/// <param name="affectsAllCommands">
	/// <see langword="true"/> when the change could affect commands
	/// beyond one named command; otherwise, <see langword="false"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="commandId"/> is <see langword="null"/>
	/// while <paramref name="affectsAllCommands"/> is <see langword="false"/>; a single-command change must name
	/// its command.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="commandId"/> is empty or whitespace-only
	/// while <paramref name="affectsAllCommands"/> is <see langword="false"/>, because no cataloged command
	/// has such an id.
	/// </exception>
	public BindingsChangedEventArgs(string? commandId, bool affectsAllCommands = false)
	{
		if (!affectsAllCommands)
			ArgumentException.ThrowIfNullOrWhiteSpace(commandId, nameof(commandId));

		CommandId = commandId;
		AffectsAllCommands = affectsAllCommands;
	}

	/// <summary>The id of the command whose bindings changed.</summary>
	/// <remarks>
	/// Meaningful only when <see cref="AffectsAllCommands"/> is <see langword="false"/>; otherwise,
	/// it is <see langword="null"/> and carries no information.
	/// </remarks>
	public string? CommandId { get; }

	/// <summary>Indicates whether commands beyond one named command could have changed.</summary>
	/// <remarks>
	/// <see langword="true"/> for <see cref="IKeyBindingService.ResetAllAsync"/>, which can change
	/// every cataloged command. It is also <see langword="true"/> for an <see cref="IKeyBindingService.ApplyAsync"/>
	/// or a <see cref="IKeyBindingService.ResetAsync"/> after which another command dispatches different bindings,
	/// such as one that took a chord under <see cref="KeyBindingConflictPolicy.Replace"/> or regained a default
	/// that the change stopped shadowing. A host refreshes every binding it renders in that case.
	/// </remarks>
	public bool AffectsAllCommands { get; }
}
