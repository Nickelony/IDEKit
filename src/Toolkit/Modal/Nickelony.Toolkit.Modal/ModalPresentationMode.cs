namespace Nickelony.Toolkit.Modal;

/// <summary>Where a modal shows: in a window of its own, or as a layer inside the window of its owner.</summary>
/// <remarks>
/// Every mode shows the same content and answers by the same roles. The settings that name a window apply
/// to the <see cref="Window"/> mode only.
/// The enum can grow as the package learns another way to present a modal, and an existing value keeps its meaning.
/// </remarks>
public enum ModalPresentationMode
{
	/// <summary>
	/// Shows the modal in a window on a desktop, and in a layer of the owner where the application has no window to open.
	/// </summary>
	/// <remarks>
	/// In Avalonia, an application with a single-view lifetime, such as one on mobile or in a browser, has no window
	/// to open.
	/// </remarks>
	Automatic = 0,

	/// <summary>
	/// Shows the modal in an operating-system window, which is the only mode that a blocking call supports.
	/// </summary>
	/// <remarks>
	/// In Avalonia, where no window can open, the modal shows in a layer of the owner instead.
	/// </remarks>
	Window = 1,

	/// <summary>
	/// Shows the modal in the overlay layer of the owner window, which dims the window behind it and keeps the keyboard
	/// focus inside the modal.
	/// </summary>
	/// <remarks>
	/// The modal answers through the asynchronous call only, because a blocking call cannot run a modal loop
	/// over an overlay. An overlay with no owner, or with an owner that has no adorner or overlay layer, shows a window
	/// instead.
	/// </remarks>
	Overlay = 2,
}
