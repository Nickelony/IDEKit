namespace Nickelony.Toolkit.Commands;

/// <summary>Says what a command does to the host and whether it needs a person.</summary>
/// <remarks>
/// The set is closed, so a host that hides or shows commands by kind needs no default branch. A bridge for agents hides
/// <see cref="Interactive"/> commands and presets.
/// </remarks>
public enum CommandKind
{
	/// <summary>The command reads state and changes nothing, so a run opens no undo step.</summary>
	Query = 1,

	/// <summary>The command changes state and needs no person, so a script or an agent may run it.</summary>
	Action = 2,

	/// <summary>The command needs a person, for example because it waits for a click in the host's window.</summary>
	Interactive = 3,
}
