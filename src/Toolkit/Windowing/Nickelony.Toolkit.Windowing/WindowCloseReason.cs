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
	/// asynchronous question, so a gate answers it without one.
	/// </summary>
	SessionEnding = 1,
}
