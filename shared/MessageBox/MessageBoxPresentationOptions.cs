#if AVALONIA
using Nickelony.Toolkit.Modal.Avalonia;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Media;
using Nickelony.Toolkit.Modal.Wpf;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// Carries what a message box says and does beyond its message, buttons and icon: its texts, its images and the
/// <see cref="ModalOptions"/> that decide how it shows.
/// </summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> or from <see cref="MessageBoxPresenter.DefaultOptions"/> and override only the
/// options needed with a <c>with</c> expression. Each option validates itself when assigned, so a bad value fails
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
public sealed record MessageBoxPresentationOptions
{
	private MessageBoxLabels _labels = MessageBoxLabels.Default;
	private ModalOptions _modal = ModalOptions.Default;

	/// <summary>The options with the default of every option.</summary>
	public static MessageBoxPresentationOptions Default { get; } = new();

	/// <summary>The texts of the box, such as the preset buttons; defaults to <see cref="MessageBoxLabels.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public MessageBoxLabels Labels
	{
		get => _labels;
		init => _labels = value ?? throw new ArgumentNullException(nameof(Labels));
	}

	/// <summary>
	/// How the box shows: in a window or as an overlay, and the settings of the window; defaults to
	/// <see cref="ModalOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <c>with</c> expression over <see cref="ModalOptions"/> changes one of them, such as
	/// <c>Modal = options.Modal with { Presentation = ModalPresentationMode.Overlay }</c>.
	/// </remarks>
	public ModalOptions Modal
	{
		get => _modal;
		init => _modal = value ?? throw new ArgumentNullException(nameof(Modal));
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

#if !AVALONIA
	/// <summary>
	/// Whether the icon is the path icon instead of the system icon or an override;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool UsePathIcons { get; init; }

	/// <summary>
	/// Whether the box plays the sound of its icon when it opens; defaults to <see langword="true"/>.
	/// </summary>
	public bool PlaySound { get; init; } = true;

	/// <summary>
	/// A sound that plays in place of the sound of the icon; defaults to <see langword="null"/>, which keeps the sound
	/// of the icon.
	/// </summary>
	/// <remarks>
	/// The sound plays only while <see cref="PlaySound"/> is <see langword="true"/>, and it plays for a box
	/// without an icon too.
	/// </remarks>
	public SystemSound? SoundOverride { get; init; }
#endif // AVALONIA
}
