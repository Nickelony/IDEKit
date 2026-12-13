using System.Windows;

namespace Nickelony.Toolkit.Windowing.Wpf;

/// <summary>The placement of a WPF window, which reads and moves it through the window system.</summary>
internal sealed class WindowPlacement(Window window, Func<Window, WindowBounds?> getTarget) : IWindowPlacement
{
	private readonly nint _handle = window.EnsureNativeWindow().Handle;

	/// <inheritdoc/>
	public WindowBounds? GetTarget() => getTarget(window);

	/// <inheritdoc/>
	public WindowBounds GetBounds() => window.GetBounds();

	// Only a window in the normal state has the rectangle that GetBounds reads, so another window has no borders to leave out.
	/// <inheritdoc/>
	public WindowBounds GetFrame() => window.WindowState is WindowState.Normal ? WindowsInterop.GetVisibleFrame(_handle) : window.GetBounds();

	/// <inheritdoc/>
	public WindowFitPlan Fit(WindowBounds wanted, WindowBounds centerOver) => window.FitToScreens(wanted, centerOver);
}
