namespace Nickelony.Toolkit.Windowing;

/// <summary>Why a window is asked to close.</summary>
/// <remarks>
/// The enum can grow, so a host that switches over it keeps a default branch.
/// </remarks>
public enum WindowCloseReason
{
	/// <summary>The user or the application closes the window, such as the close button, Alt+F4 or an exit command.</summary>
	Normal = 0,

	/// <summary>
	/// The operating system ends the session, such as a logoff or a shutdown. The system does not wait for an
	/// asynchronous question, so a gate lets the window close at once when nothing is unsaved; otherwise it asks, and the
	/// window holds up the end of the session until the user answers. A session end that skipped the question does not
	/// latch the gate: a later close asks the question when the window turned dirty by then.
	/// </summary>
	SessionEnding = 1,
}
