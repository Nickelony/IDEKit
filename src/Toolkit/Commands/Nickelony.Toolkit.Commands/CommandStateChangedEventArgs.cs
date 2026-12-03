namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Carries the news that the availability or the checked state of commands changed to the subscribers
/// of <see cref="CommandRunner.CommandStateChanged"/>.
/// </summary>
public sealed class CommandStateChangedEventArgs : EventArgs
{
	/// <param name="commandId">
	/// The id of the command that changed, or <see langword="null"/> when any command may have.
	/// </param>
	public CommandStateChangedEventArgs(string? commandId = null) => CommandId = commandId;

	/// <summary>The id of the command that changed, or <see langword="null"/> when any command may have.</summary>
	public string? CommandId { get; }
}
