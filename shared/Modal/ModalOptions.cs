#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows;

namespace Nickelony.Toolkit.Modal.Wpf;

#endif // AVALONIA

/// <summary>Carries how one modal shows: in a window or as an overlay, and the settings of its window.</summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression. Each option
/// validates itself when assigned, so a bad value fails at the object initializer.
/// </para>
/// <para>
/// The record holds no look. The look of the overlay is a property of <see cref="ModalOverlay"/> or a key of
/// <see cref="ModalResourceKeys"/>.
/// </para>
/// </remarks>
public sealed record ModalOptions
{
	private ModalPresentationMode _presentation = ModalPresentationMode.Automatic;
	private WindowStartupLocation _windowStartupLocation = WindowStartupLocation.CenterOwner;

	/// <summary>The options with the default of every option.</summary>
	public static ModalOptions Default { get; } = new();

	/// <summary>
	/// Where the modal shows: in a window of its own, or in the overlay layer of its owner;
	/// defaults to <see cref="ModalPresentationMode.Automatic"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined mode.</exception>
	/// <remarks>
	/// The settings that name a window apply to the <see cref="ModalPresentationMode.Window"/> mode only. An overlay
	/// centers itself in the owner, which is the given owner, the active window, then the main window or the single view.
	/// </remarks>
	public ModalPresentationMode Presentation
	{
		get => _presentation;
		init =>
			_presentation = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(Presentation), value, "The value is not a defined member of its enum.");
	}

	/// <summary>
	/// Whether a window blocks its owner until it closes, which applies to the window presentation only;
	/// defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A modal window disables its owner. A window that is not modal leaves the owner usable and is shown without
	/// waiting for it to close.
	/// </remarks>
	public bool IsModal { get; init; } = true;

	/// <summary>
	/// Runs on the UI thread once the modal is on screen, in both presentations, so a host plays a sound or announces it;
	/// defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A window runs it when it first becomes visible, and an overlay runs it right after it is laid out. An exception
	/// that the hook throws reaches the caller of the call that shows the modal.
	/// </remarks>
	public Action? Opened { get; init; }

	/// <summary>
	/// Where the window opens, which applies to the window presentation only; defaults to the center of its owner,
	/// and the center of the screen when it has none.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined location.</exception>
	public WindowStartupLocation WindowStartupLocation
	{
		get => _windowStartupLocation;
		init =>
			_windowStartupLocation = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(WindowStartupLocation), value, "The value is not a defined member of its enum.");
	}

	/// <summary>
	/// Whether the window has a taskbar button,
	/// which applies to the window presentation only; defaults to <see langword="false"/>.
	/// </summary>
	public bool ShowInTaskbar { get; init; }

	/// <summary>
	/// Whether the window stays above the other windows,
	/// which applies to the window presentation only; defaults to <see langword="false"/>.
	/// </summary>
	public bool Topmost { get; init; }

#if AVALONIA
	/// <summary>
	/// Whether the title bar shows the icon of the owner,
	/// which applies to the window presentation only; defaults to <see langword="true"/>.
	/// </summary>
	public bool ShowTitleBarIcon { get; init; } = true;
#else
	/// <summary>
	/// Whether the title bar shows the icon of the owner,
	/// which applies to the window presentation only; defaults to <see langword="false"/>.
	/// </summary>
	public bool ShowTitleBarIcon { get; init; }
#endif // AVALONIA

	/// <summary>
	/// The key of a style for the window in place of the window style that <see cref="ModalResourceKeys"/> names,
	/// which applies to the window presentation only; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A WPF window looks the key up as a resource instead of <c>ModalWindowStyle</c>, because an implicit style
	/// of a host for <c>Window</c> never reaches a derived type. An Avalonia window adds each space-separated name
	/// as a style class beside the class <c>ModalWindowStyleClass</c>.
	/// </remarks>
	public string? WindowStyleOverrideKey { get; init; }

#if !AVALONIA
	/// <summary>
	/// The handle of a native window, such as a WinForms form, that owns the window when the call names no WPF owner;
	/// defaults to <c>0</c>, which names none.
	/// </summary>
	/// <remarks>
	/// The handle applies to the window presentation only. A WPF owner wins
	/// over the handle, and a handle skips the search for the active window. The window opens centered on the handle's
	/// window under <see cref="WindowStartupLocation.CenterOwner"/>. A handle that is no window is ignored, so the modal
	/// opens unowned.
	/// </remarks>
	public nint OwnerHandle { get; init; }
#endif // !AVALONIA
}
