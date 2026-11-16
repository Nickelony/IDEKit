#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the drag and drop theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it.
/// </remarks>
public static class DragAndDropResourceKeys
{
	/// <summary>The brush of the line that shows between which two items a drop lands.</summary>
	public static ResourceKey DropLineBackground { get; } = Create(typeof(DropLine), nameof(DropLineBackground));

	/// <summary>
	/// The thickness of the line that shows between which two items a drop lands, as a <c>double</c>
	/// in device-independent pixels.
	/// </summary>
	public static ResourceKey DropLineThickness { get; } = Create(typeof(DropLine), nameof(DropLineThickness));

	/// <summary>The fill of the item, subtree or control that a drop lands inside.</summary>
	public static ResourceKey DropHighlightBackground { get; } = Create(typeof(DropHighlight), nameof(DropHighlightBackground));

	/// <summary>The outline of the item, subtree or control that a drop lands inside.</summary>
	public static ResourceKey DropHighlightBorderBrush { get; } = Create(typeof(DropHighlight), nameof(DropHighlightBorderBrush));

	/// <summary>
	/// The thickness of the outline of the item, subtree or control that a drop lands inside, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey DropHighlightBorderThickness { get; } = Create(typeof(DropHighlight), nameof(DropHighlightBorderThickness));

	/// <summary>
	/// The corner radius of the item, subtree or control that a drop lands inside, as a <c>CornerRadius</c>.
	/// </summary>
	public static ResourceKey DropHighlightCornerRadius { get; } = Create(typeof(DropHighlight), nameof(DropHighlightCornerRadius));

	/// <summary>The background of the text beside the pointer.</summary>
	public static ResourceKey DropHintBackground { get; } = Create(typeof(DropHint), nameof(DropHintBackground));

	/// <summary>The color of the text beside the pointer.</summary>
	public static ResourceKey DropHintForeground { get; } = Create(typeof(DropHint), nameof(DropHintForeground));

	/// <summary>
	/// The space between the edge of the text beside the pointer and its text, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey DropHintPadding { get; } = Create(typeof(DropHint), nameof(DropHintPadding));

	/// <summary>The corner radius of the text beside the pointer, as a <c>CornerRadius</c>.</summary>
	public static ResourceKey DropHintCornerRadius { get; } = Create(typeof(DropHint), nameof(DropHintCornerRadius));

	/// <summary>The background of the preview that follows the pointer.</summary>
	public static ResourceKey DragPreviewBackground { get; } = Create(typeof(DragPreview), nameof(DragPreviewBackground));

	/// <summary>The color of the text of the preview that follows the pointer.</summary>
	public static ResourceKey DragPreviewForeground { get; } = Create(typeof(DragPreview), nameof(DragPreviewForeground));

	/// <summary>The outline of the preview that follows the pointer.</summary>
	public static ResourceKey DragPreviewBorderBrush { get; } = Create(typeof(DragPreview), nameof(DragPreviewBorderBrush));

	/// <summary>The thickness of the outline of the preview that follows the pointer, as a <c>Thickness</c>.</summary>
	public static ResourceKey DragPreviewBorderThickness { get; } = Create(typeof(DragPreview), nameof(DragPreviewBorderThickness));

	/// <summary>
	/// The space between the edge of the preview that follows the pointer and its content, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey DragPreviewPadding { get; } = Create(typeof(DragPreview), nameof(DragPreviewPadding));

	/// <summary>The corner radius of the preview that follows the pointer, as a <c>CornerRadius</c>.</summary>
	public static ResourceKey DragPreviewCornerRadius { get; } = Create(typeof(DragPreview), nameof(DragPreviewCornerRadius));

	/// <summary>The opacity of the preview that follows the pointer, as a <c>double</c> between 0 and 1.</summary>
	public static ResourceKey DragPreviewOpacity { get; } = Create(typeof(DragPreview), nameof(DragPreviewOpacity));

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.DragAndDrop.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.DragAndDrop.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.DragAndDrop.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIA

	/// <summary>
	/// The keys the preview window cannot find through its own resources, which the presenter reads
	/// on the source element.
	/// </summary>
	internal static IReadOnlyList<ResourceKey> PreviewKeys { get; } =
	[
		DragPreviewBackground,
		DragPreviewForeground,
		DragPreviewBorderBrush,
		DragPreviewBorderThickness,
		DragPreviewPadding,
		DragPreviewCornerRadius,
		DragPreviewOpacity,
	];

	/// <summary>
	/// The keys of the drop indicator, which a control without them in its own window resources reads from the element
	/// it belongs to.
	/// </summary>
	internal static IReadOnlyList<ResourceKey> IndicatorKeys { get; } =
	[
		DropLineBackground,
		DropLineThickness,
		DropHighlightBackground,
		DropHighlightBorderBrush,
		DropHighlightBorderThickness,
		DropHighlightCornerRadius,
		DropHintBackground,
		DropHintForeground,
		DropHintPadding,
		DropHintCornerRadius,
	];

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
