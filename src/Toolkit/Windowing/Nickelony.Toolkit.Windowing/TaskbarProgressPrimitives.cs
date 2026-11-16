namespace Nickelony.Toolkit.Windowing;

/// <summary>
/// The native calls that show progress on the taskbar button of a window, one for each window system that has one.
/// </summary>
/// <param name="Win32">
/// Opens the taskbar list for a window by its <c>HWND</c>; answers the call that shows a state and a fraction,
/// or <see langword="null"/> when it cannot.
/// </param>
internal sealed record TaskbarProgressPrimitives(Func<nint, Action<TaskbarProgressState, double>?> Win32)
{
	internal static TaskbarProgressPrimitives Default { get; } = new(TaskbarProgressInterop.OpenWin32);
}
