#if AVALONIA
using ResourceKey = string;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the document-view theme, and the addresses of the theme files.</summary>
/// <remarks>
/// <para>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property
/// is named exactly as its key string. A theme file and the code both refer to a key through this class,
/// so a host overrides one without spelling it. The tints and the icons of a review are keys of the editor package
/// that start with <c>DiffPanel</c>, because the diff panel, the merge panel and the inline review share them.
/// </para>
/// </remarks>
public static class DocumentViewsResourceKeys
{
	/// <summary>
	/// The background of the change review panel, which shows around the toolbar, the list and the diff.
	/// </summary>
	public static ResourceKey ChangeReviewPanelBackground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelBackground));

	/// <summary>The color of the text of the change review panel, which the status line and the list take.</summary>
	public static ResourceKey ChangeReviewPanelForeground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelForeground));

	/// <summary>The background of a button of the toolbar.</summary>
	public static ResourceKey ChangeReviewPanelButtonBackground { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBackground));

	/// <summary>The color of the text of a button of the toolbar.</summary>
	public static ResourceKey ChangeReviewPanelButtonForeground { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonForeground));

	/// <summary>The border brush of a button of the toolbar.</summary>
	public static ResourceKey ChangeReviewPanelButtonBorderBrush { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBorderBrush));

	/// <summary>
	/// The background of a button of the toolbar while the pointer is over it; a pressed button shows it too unless a
	/// host defines <see cref="ChangeReviewPanelButtonBackgroundPressed"/>.
	/// </summary>
	public static ResourceKey ChangeReviewPanelButtonBackgroundHover { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBackgroundHover));

	/// <summary>
	/// The color of the text of a button of the toolbar while the pointer is over it; a pressed button shows it too
	/// unless a host defines <see cref="ChangeReviewPanelButtonForegroundPressed"/>.
	/// </summary>
	public static ResourceKey ChangeReviewPanelButtonForegroundHover { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonForegroundHover));

	/// <summary>
	/// The background of a button of the toolbar while it is pressed. The theme defines no value, so a pressed button
	/// shows <see cref="ChangeReviewPanelButtonBackgroundHover"/>, and a host that remaps only the hover pair
	/// restyles the pressed button too; a host defines this key to tell the two states apart.
	/// </summary>
	public static ResourceKey ChangeReviewPanelButtonBackgroundPressed { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBackgroundPressed));

	/// <summary>
	/// The color of the text of a button of the toolbar while it is pressed. The theme defines no value, so a pressed
	/// button shows <see cref="ChangeReviewPanelButtonForegroundHover"/>, and a host that remaps only the hover pair
	/// restyles the pressed button too; a host defines this key to tell the two states apart.
	/// </summary>
	public static ResourceKey ChangeReviewPanelButtonForegroundPressed { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonForegroundPressed));

	/// <summary>The corner radius of a button of the toolbar; 3 by default.</summary>
	public static ResourceKey ChangeReviewPanelButtonCornerRadius { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonCornerRadius));

	/// <summary>The background of the list of the reviewed documents.</summary>
	public static ResourceKey ChangeReviewPanelListBackground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListBackground));

	/// <summary>The color of the text of the list of the reviewed documents.</summary>
	public static ResourceKey ChangeReviewPanelListForeground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListForeground));

	/// <summary>The border brush of the list of the reviewed documents.</summary>
	public static ResourceKey ChangeReviewPanelListBorderBrush { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListBorderBrush));

	/// <summary>The background of the selected document of the list.</summary>
	public static ResourceKey ChangeReviewPanelListRowBackgroundSelected { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListRowBackgroundSelected));

	/// <summary>The color of the text of the selected document of the list.</summary>
	public static ResourceKey ChangeReviewPanelListRowForegroundSelected { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListRowForegroundSelected));

	/// <summary>
	/// The background of a document of the list while the pointer is over it, and the selected row keeps its own
	/// background. The WPF theme defines it as transparent, because its row draws no hover. The Avalonia theme defines
	/// no value, so a row keeps the hover of the platform theme until a host defines the key.
	/// </summary>
	public static ResourceKey ChangeReviewPanelListRowBackgroundHover { get; } =
		Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListRowBackgroundHover));

#if AVALONIA
	/// <summary>
	/// The style class of a button of the toolbar, which an Avalonia host selects to style the buttons apart from its
	/// other buttons, from the styles of a window or from later in the styles of the application, because the package
	/// styles sit in the styles of the application; a WPF host defines the style under
	/// <c>ChangeReviewPanelButtonStyle</c> instead.
	/// </summary>
	public static string ChangeReviewPanelButtonStyleClass { get; } = "nickelony-change-review-button";

	/// <summary>
	/// The style class of a document of the list of the reviewed documents, which an Avalonia host selects to style the
	/// rows apart from its other list items; a WPF host defines the style under <c>ChangeReviewPanelListRowStyle</c>
	/// instead.
	/// </summary>
	public static string ChangeReviewPanelListRowStyleClass { get; } = "nickelony-change-review-list-row";
#else
	/// <summary>
	/// The style of a button of the toolbar, which a host defines to style the buttons apart from its other buttons;
	/// the theme defines the flat style of the panel under it, so a host style replaces that one, and a host style that
	/// is <c>BasedOn</c> this key extends it.
	/// </summary>
	public static ResourceKey ChangeReviewPanelButtonStyle { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonStyle));

	/// <summary>
	/// The style of a document of the list, which a host defines to style the rows apart from its other list items; the
	/// theme defines the style of the panel under it, so a host style replaces that one, and a host style that is
	/// <c>BasedOn</c> this key extends it.
	/// </summary>
	public static ResourceKey ChangeReviewPanelListRowStyle { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListRowStyle));
#endif // AVALONIA

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.Documents.Views.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.CodeKit.Documents.Views.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.CodeKit.Documents.Views.Wpf;component/Themes/Dark.xaml");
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
