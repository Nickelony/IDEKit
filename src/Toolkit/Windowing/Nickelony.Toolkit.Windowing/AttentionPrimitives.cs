namespace Nickelony.Toolkit.Windowing;

/// <summary>The native calls that mark a window as one that wants attention, one for each window system.</summary>
/// <param name="Win32">
/// Flashes the taskbar button of a window by its <c>HWND</c>; answers the call
/// that stops it, or <see langword="null"/> when it cannot.
/// </param>
/// <param name="Cocoa">
/// Bounces the Dock icon of the application; answers the call that stops it, or <see langword="null"/> when it cannot.
/// </param>
/// <param name="X11">
/// Sets the urgency hint of a window by its identifier; answers the call
/// that clears it, or <see langword="null"/> when it cannot.
/// </param>
internal sealed record AttentionPrimitives(Func<nint, Action?> Win32, Func<nint, Action?> Cocoa, Func<nint, Action?> X11)
{
	internal static AttentionPrimitives Default { get; } =
		new(AttentionInterop.FlashWin32, AttentionInterop.BounceCocoa, AttentionInterop.MarkUrgentX11);
}
