#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.QuickPick.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the quick-pick theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it. The three opacities are <see cref="double"/> resources, and the other keys are brushes. The input
/// takes the colors of the box, and a host colors it apart from the box with the three input keys, which no theme defines.
/// </remarks>
public static class QuickPickResourceKeys
{
	/// <summary>The background of the box and of its input.</summary>
	public static ResourceKey QuickPickBoxBackground { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxBackground));

	/// <summary>The text color of the input, the placeholder and the rows.</summary>
	public static ResourceKey QuickPickBoxForeground { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxForeground));

	/// <summary>The border brush of the box and of its input.</summary>
	public static ResourceKey QuickPickBoxBorderBrush { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxBorderBrush));

	/// <summary>The background of the input, which a host defines to color it apart from the box; no theme defines it.</summary>
	public static ResourceKey QuickPickBoxInputBackground { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxInputBackground));

	/// <summary>The border brush of the input, which a host defines to color it apart from the box; no theme defines it.</summary>
	public static ResourceKey QuickPickBoxInputBorderBrush { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxInputBorderBrush));

	/// <summary>
	/// The text color of the input, of its caret and of the placeholder, which a host defines to color them apart from the box;
	/// no theme defines it.
	/// </summary>
	public static ResourceKey QuickPickBoxInputForeground { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxInputForeground));

	/// <summary>The background of the selected row, which is the row the controller calls active.</summary>
	public static ResourceKey QuickPickBoxRowBackgroundSelected { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxRowBackgroundSelected));

	/// <summary>
	/// The background of the row under the pointer, which is not drawn over the selected row and which a heading, a message and
	/// a disabled item do not take.
	/// </summary>
	public static ResourceKey QuickPickBoxRowBackgroundHover { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxRowBackgroundHover));

	/// <summary>The text color of the selected row.</summary>
	public static ResourceKey QuickPickBoxRowForegroundSelected { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxRowForegroundSelected));

	/// <summary>The color of the bar that shows a slow query.</summary>
	public static ResourceKey QuickPickBoxBusyBarForeground { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxBusyBarForeground));

	/// <summary>
	/// The opacity of the description, the detail, the trailing text, a separator and the empty row, so they stay
	/// readable on the selected background, as a <c>double</c>.
	/// </summary>
	public static ResourceKey QuickPickBoxRowOpacityDimmed { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxRowOpacityDimmed));

	/// <summary>The opacity of the whole row of a disabled item, as a <c>double</c>.</summary>
	public static ResourceKey QuickPickBoxRowOpacityDisabled { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxRowOpacityDisabled));

	/// <summary>The opacity of the placeholder text, as a <c>double</c>.</summary>
	public static ResourceKey QuickPickBoxPlaceholderOpacity { get; } = Create(typeof(QuickPickBox), nameof(QuickPickBoxPlaceholderOpacity));

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.QuickPick.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.QuickPick.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.QuickPick.Wpf;component/Themes/Dark.xaml");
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
