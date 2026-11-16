namespace Nickelony.Toolkit.Windowing;

/// <summary>What the taskbar button of a window shows as progress.</summary>
/// <remarks>
/// The enum can grow as the package supports another look of the button, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum TaskbarProgressState
{
	/// <summary>The button shows no progress.</summary>
	None = 0,

	/// <summary>The button shows a bar that runs on while the amount of work is unknown.</summary>
	Indeterminate = 1,

	/// <summary>The button shows the fraction done as a bar in the normal color.</summary>
	Normal = 2,

	/// <summary>The button shows the fraction done as a bar in the error color, for work that failed.</summary>
	Error = 3,

	/// <summary>The button shows the fraction done as a bar in the paused color, for work that waits.</summary>
	Paused = 4,
}
