namespace Nickelony.Toolkit.MessageBox;

/// <summary>Where a message box shows: in a window of its own, or as a layer inside the window of its owner.</summary>
/// <remarks>
/// Both modes show the same content and answer by the same roles. The settings that name a window apply
/// to the <see cref="Window"/> mode only.
/// </remarks>
public enum MessageBoxPresentationMode
{
	/// <summary>
	/// The box shows in a window on a desktop, and in a layer of the owner where the application has no window to open,
	/// such as the single-view lifetime of Avalonia on mobile or in a browser.
	/// </summary>
	Automatic = 0,

	/// <summary>
	/// The box shows in an operating-system window, which is the only mode that the synchronous WPF call supports.
	/// Where no window can open, the box shows in a layer of the owner instead.
	/// </summary>
	Window = 1,

	/// <summary>
	/// The box shows in the overlay layer of the owner window, which dims the window behind it, keeps the keyboard
	/// focus inside the box and answers by the asynchronous call only.
	/// </summary>
	Overlay = 2,
}
