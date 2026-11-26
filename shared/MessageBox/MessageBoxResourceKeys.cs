#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the message box theme, and the addresses of the theme files.</summary>
/// <remarks>
/// <para>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it.
/// </para>
/// <para>
/// A WPF host defines the style of the message box buttons under <c>MessageBoxContentButtonStyle</c> and of the text field of a
/// prompt under <c>MessageBoxContentInputStyle</c>, and the theme leaves both undefined. An Avalonia host styles the classes
/// <c>MessageBoxContentButtonStyleClass</c> and <c>MessageBoxContentInputStyleClass</c> instead.
/// </para>
/// <para>
/// The overlay and the window that show a box belong to <c>Nickelony.Toolkit.Modal</c>, so their keys are the ones of
/// <c>ModalResourceKeys</c>.
/// </para>
/// </remarks>
public static class MessageBoxResourceKeys
{
	/// <summary>The background of the content of a message box, behind the icon and the message.</summary>
	public static ResourceKey MessageBoxContentBackground { get; } = Create(typeof(MessageBoxContent), nameof(MessageBoxContentBackground));

	/// <summary>The text color of the content of a message box.</summary>
	public static ResourceKey MessageBoxContentForeground { get; } = Create(typeof(MessageBoxContent), nameof(MessageBoxContentForeground));

	/// <summary>The border brush of the content of a message box.</summary>
	public static ResourceKey MessageBoxContentBorderBrush { get; } = Create(typeof(MessageBoxContent), nameof(MessageBoxContentBorderBrush));

	/// <summary>The background of the bar behind the buttons.</summary>
	public static ResourceKey MessageBoxContentButtonsPanelBackground { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentButtonsPanelBackground));

	/// <summary>The geometry of the path icon of a question box, as a <c>Geometry</c>.</summary>
	public static ResourceKey MessageBoxContentQuestionIconGeometry { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentQuestionIconGeometry));

	/// <summary>The geometry of the path icon of an error box, as a <c>Geometry</c>.</summary>
	public static ResourceKey MessageBoxContentErrorIconGeometry { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentErrorIconGeometry));

	/// <summary>The geometry of the path icon of a warning box, as a <c>Geometry</c>.</summary>
	public static ResourceKey MessageBoxContentWarningIconGeometry { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentWarningIconGeometry));

	/// <summary>The geometry of the path icon of an information box, as a <c>Geometry</c>.</summary>
	public static ResourceKey MessageBoxContentInformationIconGeometry { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentInformationIconGeometry));

	/// <summary>The brush that fills the path icon of a question box.</summary>
	public static ResourceKey MessageBoxContentQuestionIconBrush { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentQuestionIconBrush));

	/// <summary>The brush that fills the path icon of an error box.</summary>
	public static ResourceKey MessageBoxContentErrorIconBrush { get; } = Create(typeof(MessageBoxContent), nameof(MessageBoxContentErrorIconBrush));

	/// <summary>The brush that fills the path icon of a warning box.</summary>
	public static ResourceKey MessageBoxContentWarningIconBrush { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentWarningIconBrush));

	/// <summary>The brush that fills the path icon of an information box.</summary>
	public static ResourceKey MessageBoxContentInformationIconBrush { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentInformationIconBrush));

	/// <summary>
	/// The text color of the message that the check of an input shows below it, such as the message of a refused
	/// prompt text.
	/// </summary>
	public static ResourceKey MessageBoxContentInputErrorForeground { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentInputErrorForeground));

#if AVALONIA
	/// <summary>
	/// The style class that every button of a message box carries, which a host styles to look apart
	/// from its other buttons; the theme styles none.
	/// </summary>
	public static string MessageBoxContentButtonStyleClass { get; } = "nickelony-message-box-button";

	/// <summary>
	/// The style class that the text field of a prompt carries, which a host styles to restyle the field without
	/// searching the visual tree for it; the theme styles none.
	/// </summary>
	public static string MessageBoxContentInputStyleClass { get; } = "nickelony-message-box-input";

	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.MessageBox.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The text color of the hint that the text field of a prompt shows while it is empty; the Avalonia text box draws
	/// its own hint.
	/// </summary>
	public static ResourceKey MessageBoxContentInputPlaceholderForeground { get; } =
		Create(typeof(MessageBoxContent), nameof(MessageBoxContentInputPlaceholderForeground));

	/// <summary>
	/// The style of every button of a message box, which a host defines to style these buttons apart
	/// from its other buttons; the theme defines none.
	/// </summary>
	/// <remarks>
	/// A message box looks it up as a resource key of a <c>Style</c> and keeps the style of the button type
	/// when no resource has it.
	/// </remarks>
	public static ResourceKey MessageBoxContentButtonStyle { get; } = Create(typeof(MessageBoxContent), nameof(MessageBoxContentButtonStyle));

	/// <summary>
	/// The style of the text field of a prompt, which a host defines to restyle the field without searching the visual
	/// tree for it; the theme defines none.
	/// </summary>
	/// <remarks>
	/// A message box looks it up as a resource key of a <c>Style</c> for <c>TextBox</c>, from the field once it is loaded,
	/// and keeps the style of the text box type when no resource has it.
	/// </remarks>
	public static ResourceKey MessageBoxContentInputStyle { get; } = Create(typeof(MessageBoxContent), nameof(MessageBoxContentInputStyle));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.MessageBox.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.MessageBox.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIA

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIA
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIA
	}
}
