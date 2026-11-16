namespace Nickelony.Samples;

/// <summary>
/// The text that the output panel shows now: the log of the commands that ran and the output of the run command.
/// </summary>
/// <param name="output">The whole text of the panel.</param>
/// <param name="reveal">Whether the window brings the panel to the front, as it does for the output of a run.</param>
internal sealed class OutputChangedEventArgs(string output, bool reveal) : EventArgs
{
	internal string Output { get; } = output;
	internal bool Reveal { get; } = reveal;
}
