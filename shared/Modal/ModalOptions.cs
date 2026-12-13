#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows;
using Nickelony.Toolkit.Windowing;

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
	private double _minWidth;
	private double _minHeight;

	/// <summary>The options with the default of every option.</summary>
	public static ModalOptions Default { get; } = new();

	/// <summary>
	/// Where the modal shows: in a window of its own, or in the overlay layer of its owner;
	/// defaults to <see cref="ModalPresentationMode.Automatic"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined mode.</exception>
	/// <remarks>
	/// The settings that name a window apply to the <see cref="ModalPresentationMode.Window"/> mode only. An overlay
	/// centers itself in the owner, which is the given owner, the active window, then the main window when it is shown,
	/// or the single view. An <see cref="ModalPresentationMode.Overlay"/> with no owner, or with an owner that has no
	/// adorner or overlay layer, shows a window instead.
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
	/// waiting for it to close. An Avalonia window needs an owner window to be a dialog, and one without an owner opens beside
	/// the other windows.
	/// </remarks>
	public bool IsModal { get; init; } = true;

	/// <summary>
	/// Runs on the UI thread once the modal is on screen, in both presentations, so a host plays a sound or announces it;
	/// defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A window runs it as it first becomes visible, before its final placement, and an overlay runs it right after it is laid
	/// out. A host that places the window itself sets <see cref="WindowStartupLocation.Manual"/>, because the toolkit centers a window
	/// that opens in the center once it has its size. An exception
	/// that the hook throws takes the modal down again, leaves the session open, and reaches the caller of the call that shows
	/// the modal, or the task of a WPF dialog that opens after the call returned.
	/// </remarks>
	public Action? Opened { get; init; }

	/// <summary>
	/// Asks whether the user may close the window with its close button or Alt+F4, which applies to the window presentation
	/// only; defaults to <see langword="null"/>, which lets the user close it.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The window stays open when the call returns <see langword="false"/>, so a host keeps a dialog with a pending
	/// operation open. It runs on the UI thread, once for each attempt, and only while the session is open.
	/// </para>
	/// <para>
	/// The call never keeps the session from ending: a content that completes the session, a host that dismisses it, and an
	/// owner that closes all close the window without asking.
	/// </para>
	/// </remarks>
	public Func<bool>? CanClose { get; init; }

	/// <summary>
	/// Where the window opens, which applies to the window presentation only; defaults to the center of its owner,
	/// and the center of the screen when it has none.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined location.</exception>
	/// <remarks>
	/// A WPF window is centered again once its size is known, over the frame that the user sees of its owner, which may be a WPF
	/// window, a native window or a maximized one, and kept on the working area of the monitor. A window with no owner, or whose owner
	/// is hidden, is centered on the working area of the monitor under the mouse cursor; an owner that is minimized keeps the window
	/// on its own monitor. <see cref="WindowStartupLocation.CenterScreen"/> centers on the monitor of the owner, as WPF does, and on
	/// the monitor under the cursor only when the window has no visible owner.
	/// </remarks>
	public WindowStartupLocation WindowStartupLocation
	{
		get => _windowStartupLocation;
		init =>
			_windowStartupLocation = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(WindowStartupLocation), value, "The value is not a defined member of its enum.");
	}

	/// <summary>
	/// Whether the window takes the focus when it opens, which applies to the window presentation only; defaults to
	/// <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The option is meant for a window that is not modal (<see cref="IsModal"/> set to <see langword="false"/>), such as a notice
	/// that nobody asked for while the user works in another window: the window that was active stays active, and the keyboard keeps
	/// writing there. The window is then in front of its owner but inactive, and the user activates it by clicking it or by its
	/// taskbar button when it has one.
	/// </para>
	/// <para>
	/// A modal dialog disables its owner and the other windows of the thread, and Windows takes the keyboard focus from a window it
	/// disables, so a modal dialog that opens inactive leaves the keys going nowhere until the user activates it. A host that clears
	/// the option on a modal dialog accepts that.
	/// </para>
	/// <para>
	/// A WPF window waits with its initial focus, which is the default button or the place that an <see cref="IModalContent"/> asks
	/// for, until the user activates it, because moving the focus into a window activates it.
	/// </para>
	/// </remarks>
	public bool ShowActivated { get; init; } = true;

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

	/// <summary>
	/// Whether the user can resize the window, which applies to the window presentation only;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The window opens at the size of its content either way, and a user who resizes it sets the size from then on.
	/// </remarks>
	public bool CanResize { get; init; }

	/// <summary>
	/// The smallest width of the window in device-independent units, which applies to the window presentation only;
	/// defaults to <c>0.0</c>, which sets no minimum.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not a finite number.</exception>
	public double MinWidth
	{
		get => _minWidth;
		init => _minWidth = ValidateSize(value, nameof(MinWidth));
	}

	/// <summary>
	/// The smallest height of the window in device-independent units, which applies to the window presentation only;
	/// defaults to <c>0.0</c>, which sets no minimum.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not a finite number.</exception>
	public double MinHeight
	{
		get => _minHeight;
		init => _minHeight = ValidateSize(value, nameof(MinHeight));
	}

#if AVALONIA
	/// <summary>
	/// Whether the title bar shows the icon of the owner,
	/// which applies to the window presentation only; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// The default is <see langword="true"/> because <see langword="false"/> only sets the icon of the window to
	/// <see langword="null"/>, which shows the default icon of the platform and not none; WPF defaults to
	/// <see langword="false"/> because it hides the icon by the Windows convention of a dialog.
	/// </remarks>
	public bool ShowTitleBarIcon { get; init; } = true;
#else
	/// <summary>
	/// Whether the title bar shows the icon of the owner,
	/// which applies to the window presentation only; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The default is <see langword="false"/> because the window hides its title bar icon, which is the Windows convention of a
	/// dialog; Avalonia defaults to <see langword="true"/>, because there <see langword="false"/> only sets the icon of the
	/// window to <see langword="null"/>, which shows the default icon of the platform and not none.
	/// </remarks>
	public bool ShowTitleBarIcon { get; init; }
#endif // AVALONIA

#if AVALONIA
	/// <summary>
	/// The space-separated style classes to add to the window, beside the class that <see cref="ModalResourceKeys"/>
	/// names, which applies to the window presentation only; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// An Avalonia window adds each name as a style class beside the class <c>ModalWindowStyleClass</c>.
	/// </remarks>
	public string? WindowStyleClasses { get; init; }
#else
	/// <summary>
	/// The key of a style for the window in place of the window style that <see cref="ModalResourceKeys"/> names,
	/// which applies to the window presentation only; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A WPF window looks the key up as a resource instead of <c>ModalWindowStyle</c>, because an implicit style
	/// of a host for <c>Window</c> never reaches a derived type.
	/// </remarks>
	public string? WindowStyleKey { get; init; }
#endif // AVALONIA

#if !AVALONIA
	/// <summary>
	/// The native window, such as a WinForms form, that owns the window when the call names no WPF owner; defaults to
	/// <see langword="null"/>, which names none.
	/// </summary>
	/// <remarks>
	/// The owner applies to the window presentation only. A WPF owner wins over it, and a native owner skips the search for
	/// the active window. The window opens centered on the native window under <see cref="WindowStartupLocation.CenterOwner"/>.
	/// A native owner that is no live Win32 window, such as a handle of 0 or of a closed window, owns nothing, so the modal
	/// opens unowned, and it still skips the search for the active window, so a host passes <see langword="null"/> for none.
	/// </remarks>
	public NativeWindow? NativeOwner { get; init; }
#endif // !AVALONIA

	private static double ValidateSize(double value, string name)
	{
		if (!double.IsFinite(value) || value < 0.0)
			throw new ArgumentOutOfRangeException(name, value, "The value must be a finite number that is not negative.");

		return value;
	}
}
