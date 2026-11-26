#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.Modal;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Media;
using System.Windows;
using Nickelony.Toolkit.Modal;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// Carries what a message box says and does beyond its message, buttons and icon: its texts, its images and the way
/// it shows.
/// </summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> or from <see cref="MessageBoxWindow.DefaultOptions"/> and override only the options
/// needed with a <c>with</c> expression. Each option validates itself when assigned, so a bad value fails
/// at the object initializer.
/// </para>
/// <para>
/// The record holds no look. The look is a property of <see cref="MessageBoxContent"/>
/// or a key of <see cref="MessageBoxResourceKeys"/>, and <see cref="ConfigureContent"/> sets a property for one box.
/// </para>
/// <para>
/// An image is shared by every box that reads the record, so it is not mutated after the record is built.
/// </para>
/// </remarks>
public sealed record MessageBoxWindowOptions
{
	private MessageBoxLabels _labels = MessageBoxLabels.Default;
	private WindowStartupLocation _windowStartupLocation = WindowStartupLocation.CenterOwner;
	private ModalPresentationMode _presentation = ModalPresentationMode.Automatic;

	/// <summary>The options with the default of every option.</summary>
	public static MessageBoxWindowOptions Default { get; } = new();

	/// <summary>The texts of the preset buttons; defaults to <see cref="MessageBoxLabels.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public MessageBoxLabels Labels
	{
		get => _labels;
		init => _labels = value ?? throw new ArgumentNullException(nameof(Labels));
	}

	/// <summary>
	/// Where the box shows: in a window of its own, or in the overlay layer of its owner;
	/// defaults to <see cref="ModalPresentationMode.Automatic"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined mode.</exception>
	/// <remarks>
	/// The settings that name a window
	/// apply to the <see cref="ModalPresentationMode.Window"/> mode only. An overlay centers itself in the owner,
	/// which is the given owner, the active window, then the main window or the single view.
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
	/// An image shown beside the message in place of any icon, even for a box without an icon;
	/// defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The image takes the size of the icon area, and the box plays the sound of no icon.
	/// </remarks>
	public IconImage? CustomIcon { get; init; }

	/// <summary>
	/// The image shown instead of the icon of a question box; defaults to <see langword="null"/>, which keeps the icon.
	/// </summary>
	public IconImage? QuestionIconOverride { get; init; }

	/// <summary>
	/// The image shown instead of the icon of an error box; defaults to <see langword="null"/>, which keeps the icon.
	/// </summary>
	public IconImage? ErrorIconOverride { get; init; }

	/// <summary>
	/// The image shown instead of the icon of a warning box; defaults to <see langword="null"/>, which keeps the icon.
	/// </summary>
	public IconImage? WarningIconOverride { get; init; }

	/// <summary>
	/// The image shown instead of the icon of an information box; defaults to <see langword="null"/>,
	/// which keeps the icon.
	/// </summary>
	public IconImage? InformationIconOverride { get; init; }

	/// <summary>
	/// Receives the content of the box before it shows, so a host sets a property of the content or its template
	/// for this box; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The hook runs on the UI thread of the call, in both presentations, once the content holds the message,
	/// the icon and the input, and before it holds the buttons. A property it sets wins over the theme,
	/// and an exception it throws reaches the caller of the call that shows the box.
	/// </remarks>
	public Action<MessageBoxContent>? ConfigureContent { get; init; }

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
	/// The key of a style for the window in place of the window style that <see cref="MessageBoxResourceKeys"/> names,
	/// which applies to the window presentation only; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A WPF window looks the key up as a resource instead of <c>MessageBoxWindowStyle</c>, because an implicit style
	/// of a host for <c>Window</c> never reaches a derived type. An Avalonia window adds each space-separated name
	/// as a style class beside the class <c>MessageBoxWindowStyleClass</c>.
	/// </remarks>
	public string? WindowStyleOverrideKey { get; init; }

#if !AVALONIA
	/// <summary>
	/// Whether the icon is the path icon instead of the system icon or an override;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool UsePathIcons { get; init; }

	/// <summary>
	/// The handle of a native window, such as a WinForms form, that owns the box when the call names no WPF owner;
	/// defaults to <c>0</c>, which names none.
	/// </summary>
	/// <remarks>
	/// The handle applies to the window presentation only. A WPF owner wins
	/// over the handle, and a handle skips the search for the active window. The window opens centered on the handle's
	/// window under <see cref="WindowStartupLocation.CenterOwner"/>. A handle that is no window is ignored, so the box
	/// opens unowned.
	/// </remarks>
	public nint OwnerHandle { get; init; }

	/// <summary>
	/// Whether the box plays the sound of its icon when it opens; defaults to <see langword="true"/>.
	/// </summary>
	public bool PlaysSound { get; init; } = true;

	/// <summary>
	/// A sound that plays in place of the sound of the icon; defaults to <see langword="null"/>, which keeps the sound
	/// of the icon.
	/// </summary>
	/// <remarks>
	/// The sound plays only while <see cref="PlaysSound"/> is <see langword="true"/>, and it plays for a box
	/// without an icon too.
	/// </remarks>
	public SystemSound? SoundOverride { get; init; }
#endif // AVALONIA
}
