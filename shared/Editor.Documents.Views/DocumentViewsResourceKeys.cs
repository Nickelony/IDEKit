#if AVALONIAEDIT
using ResourceKey = string;
#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIAEDIT

/// <summary>The resource keys of the document-view theme, and the addresses of the theme files.</summary>
/// <remarks>
/// <para>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named exactly as its key string.
/// A theme file and the code both refer to a key through this class, so a host overrides one without spelling it. The tints and the icons of a review
/// are keys of the editor package that start with <c>DiffPanel</c>, because the diff panel, the merge panel and the inline review share them.
/// </para>
/// </remarks>
public static class DocumentViewsResourceKeys
{
	/// <summary>The background of the change review panel, which shows around the toolbar, the list and the diff.</summary>
	public static ResourceKey ChangeReviewPanelBackground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelBackground));

	/// <summary>The color of the text of the change review panel, which the status line and the list take.</summary>
	public static ResourceKey ChangeReviewPanelForeground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelForeground));

	/// <summary>The background of a button of the toolbar.</summary>
	public static ResourceKey ChangeReviewPanelButtonBackground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBackground));

	/// <summary>The color of the text of a button of the toolbar.</summary>
	public static ResourceKey ChangeReviewPanelButtonForeground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonForeground));

	/// <summary>The border brush of a button of the toolbar.</summary>
	public static ResourceKey ChangeReviewPanelButtonBorderBrush { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBorderBrush));

	/// <summary>The background of a button of the toolbar while the pointer is over it or it is pressed.</summary>
	public static ResourceKey ChangeReviewPanelButtonBackgroundHover { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonBackgroundHover));

	/// <summary>The color of the text of a button of the toolbar while the pointer is over it or it is pressed.</summary>
	public static ResourceKey ChangeReviewPanelButtonForegroundHover { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelButtonForegroundHover));

	/// <summary>The background of the list of the reviewed documents.</summary>
	public static ResourceKey ChangeReviewPanelListBackground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListBackground));

	/// <summary>The color of the text of the list of the reviewed documents.</summary>
	public static ResourceKey ChangeReviewPanelListForeground { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListForeground));

	/// <summary>The border brush of the list of the reviewed documents.</summary>
	public static ResourceKey ChangeReviewPanelListBorderBrush { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListBorderBrush));

	/// <summary>The background of the selected document of the list.</summary>
	public static ResourceKey ChangeReviewPanelListItemBackgroundSelected { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListItemBackgroundSelected));

	/// <summary>The color of the text of the selected document of the list.</summary>
	public static ResourceKey ChangeReviewPanelListItemForegroundSelected { get; } = Create(typeof(ChangeReviewPanel), nameof(ChangeReviewPanelListItemForegroundSelected));

#if AVALONIAEDIT
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.Documents.Views.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go back from Dark.</summary>
	public static Uri LightThemeUri { get; } = new("pack://application:,,,/Nickelony.CodeKit.Documents.Views.Wpf;component/Themes/Light.xaml");

	/// <summary>The address of the Dark theme dictionary, which a WPF host merges into its application resources for a dark look.</summary>
	public static Uri DarkThemeUri { get; } = new("pack://application:,,,/Nickelony.CodeKit.Documents.Views.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIAEDIT

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIAEDIT
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIAEDIT
	}
}
