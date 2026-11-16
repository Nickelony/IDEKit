namespace Nickelony.Toolkit.Commands;

/// <summary>Says what a command does to the host and whether it needs a person.</summary>
/// <remarks>
/// The set is closed because a kind gives one of three answers: the command only reads, it changes state
/// and needs no person, or it needs a person. A host that hides or shows commands by kind needs no default branch.
/// A bridge for agents refuses <see cref="Interactive"/> commands and presets whatever the host lets it reach.
/// </remarks>
public enum CommandKind
{
	/// <summary>The command reads state and changes nothing, so a run opens no undo step.</summary>
	Query = 1,

	/// <summary>The command changes state and needs no person, so a script or an agent may run it.</summary>
	Action = 2,

	/// <summary>
	/// The command needs a person, because it waits for a click in the host's window
	/// or because it must not run unattended.
	/// </summary>
	Interactive = 3,
}
