namespace Nickelony.Toolkit.Windowing;

/// <summary>A request for the attention of the user that stays in force until it is disposed.</summary>
/// <remarks>
/// <para>
/// The desktop marks a window that wants attention in its own way: the taskbar button of the window flashes on Windows
/// until the window comes to the front, the Dock icon bounces on macOS until the application is active, and the window
/// takes the urgency hint on X11. Wayland lets an application ask for none, and a handle of an unknown kind
/// has nothing to mark, so the request does nothing there.
/// </para>
/// <para>
/// The request must be made, and disposed, on the thread of the user interface, because AppKit calls
/// only from the main thread. Disposing the handle takes the request back and is safe to repeat.
/// </para>
/// </remarks>
public sealed class WindowAttentionHandle : IDisposable
{
	private Action? _takeBack;

	private WindowAttentionHandle(Action? takeBack) => _takeBack = takeBack;

	/// <summary>
	/// Whether the request was made, which is <see langword="false"/> where there is nothing to mark.
	/// </summary>
	/// <remarks>
	/// On Windows the answer of the flash call says nothing about the call itself, so <see langword="true"/> means that the
	/// request was made, not that the desktop took it.
	/// </remarks>
	public bool IsInForce => Volatile.Read(ref _takeBack) is not null;

	/// <summary>Asks the desktop to mark a window as one that wants the attention of the user.</summary>
	/// <param name="window">The native handle of the window.</param>
	/// <returns>
	/// The handle of the request, which the caller disposes when the window has the attention of the user.
	/// </returns>
	public static WindowAttentionHandle Request(NativeWindow window) => Request(window, AttentionPrimitives.Default);

	internal static WindowAttentionHandle Request(NativeWindow window, AttentionPrimitives primitives)
	{
		Func<nint, Action?>? ask = window.Kind switch
		{
			NativeWindowKind.Win32 => primitives.Win32,
			NativeWindowKind.Cocoa => primitives.Cocoa,
			NativeWindowKind.X11 => primitives.X11,
			_ => null,
		};

		return new WindowAttentionHandle(ask?.Invoke(window.Handle));
	}

	/// <summary>Takes the request back.</summary>
	public void Dispose() => Interlocked.Exchange(ref _takeBack, null)?.Invoke();
}
