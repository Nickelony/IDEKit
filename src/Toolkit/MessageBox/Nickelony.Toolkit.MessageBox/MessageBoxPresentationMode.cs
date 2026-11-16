namespace Nickelony.Toolkit.MessageBox;

/// <summary>Where a message box shows: in a window of its own, or as a layer inside the window of its owner.</summary>
/// <remarks>
/// Every mode shows the same content and answers by the same roles. The settings that name a window apply
/// to the <see cref="Window"/> mode only.
/// </remarks>
public enum MessageBoxPresentationMode
{
	/// <summary>
	/// Shows the box in a window on a desktop, and in a layer of the owner where the application has no window to open.
	/// </summary>
	/// <remarks>
	/// In Avalonia, an application with a single-view lifetime, such as one on mobile or in a browser, has no window
	/// to open.
	/// </remarks>
	Automatic = 0,

	/// <summary>
	/// Shows the box in an operating-system window, which is the only mode that the synchronous WPF call supports.
	/// </summary>
	/// <remarks>
	/// In Avalonia, where no window can open, the box shows in a layer of the owner instead.
	/// </remarks>
	Window = 1,

	/// <summary>
	/// Shows the box in the overlay layer of the owner window, which dims the window behind it and keeps the keyboard
	/// focus inside the box.
	/// </summary>
	/// <remarks>
	/// The box answers through the asynchronous call only, because the blocking WPF call cannot run a modal loop
	/// over an overlay.
	/// </remarks>
	Overlay = 2,
}
