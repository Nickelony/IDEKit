namespace Nickelony.Samples;

/// <summary>The status message of the window and the signals that its status bar items may have changed.</summary>
/// <remarks>
/// A window that opens after a message was reported reads <see cref="Message"/> once, because nothing raised
/// <see cref="StatusChanged"/> for a notice from the start.
/// </remarks>
internal sealed class SampleStatusBar
{
	/// <summary>Raised with a one-line message after a command ran or failed.</summary>
	internal event EventHandler<StatusChangedEventArgs>? StatusChanged;

	/// <summary>Raised after the indentation of the active pane changed, so the status bar follows.</summary>
	internal event EventHandler? IndentationChanged;

	/// <summary>
	/// Raised after the encoding or the line terminators of the active pane may have changed, so the status
	/// bar follows.
	/// </summary>
	internal event EventHandler? FormatChanged;

	/// <summary>
	/// The message that the status line shows now: the last one <see cref="StatusChanged"/> carried, or the notice
	/// of a start-up problem.
	/// </summary>
	internal string Message { get; private set; } = string.Empty;

	/// <summary>Replaces the message of the status line and raises <see cref="StatusChanged"/>.</summary>
	internal void Report(string message)
	{
		Message = message;
		StatusChanged?.Invoke(this, new StatusChangedEventArgs(message));
	}

	/// <summary>Raises <see cref="IndentationChanged"/>.</summary>
	internal void NotifyIndentationChanged() => IndentationChanged?.Invoke(this, EventArgs.Empty);

	/// <summary>Raises <see cref="FormatChanged"/>.</summary>
	internal void NotifyFormatChanged() => FormatChanged?.Invoke(this, EventArgs.Empty);
}
