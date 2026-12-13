namespace Nickelony.Toolkit.Windowing.Wpf;

/// <summary>A window and the bounds it centers on, as the centering sees them, so that its passes can run against a stand-in.</summary>
internal interface IWindowPlacement
{
	/// <summary>Gets the bounds to center on, or <see langword="null"/> when there is nothing to center on now.</summary>
	WindowBounds? GetTarget();

	/// <summary>Gets the rectangle of the window in the pixels of the virtual desktop.</summary>
	WindowBounds GetBounds();

	/// <summary>Gets the frame that the user sees of the window, which leaves out the invisible resize borders of the rectangle.</summary>
	WindowBounds GetFrame();

	/// <summary>Moves and sizes the window to the bounds it wants, kept on the monitors that exist now.</summary>
	/// <param name="wanted">The bounds the window wants.</param>
	/// <param name="centerOver">The bounds to center the rectangle of the window over.</param>
	/// <returns>The plan the window now follows.</returns>
	WindowFitPlan Fit(WindowBounds wanted, WindowBounds centerOver);
}
