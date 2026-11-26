#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the dialog theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it. The padding of the button row is a <c>Thickness</c>, and the other keys are brushes.
/// </remarks>
public static class DialogsResourceKeys
{
	/// <summary>The background of the frame, behind the content and the button row.</summary>
	public static ResourceKey DialogFrameBackground { get; } = Create(typeof(DialogFrame), nameof(DialogFrameBackground));

	/// <summary>The text color of the frame, which the content inherits.</summary>
	public static ResourceKey DialogFrameForeground { get; } = Create(typeof(DialogFrame), nameof(DialogFrameForeground));

	/// <summary>The background of the row of buttons below the content.</summary>
	public static ResourceKey DialogFrameButtonRowBackground { get; } = Create(typeof(DialogFrame), nameof(DialogFrameButtonRowBackground));

	/// <summary>The color of the line between the content and the row of buttons.</summary>
	public static ResourceKey DialogFrameButtonRowBorderBrush { get; } = Create(typeof(DialogFrame), nameof(DialogFrameButtonRowBorderBrush));

	/// <summary>The space around the buttons of the row, as a <c>Thickness</c>.</summary>
	public static ResourceKey DialogFrameButtonRowPadding { get; } = Create(typeof(DialogFrame), nameof(DialogFrameButtonRowPadding));

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.Dialogs.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.Dialogs.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.Dialogs.Wpf;component/Themes/Dark.xaml");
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
