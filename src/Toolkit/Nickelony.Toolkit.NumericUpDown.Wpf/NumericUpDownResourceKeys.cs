using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>The resource keys of the numeric field theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is a <see cref="ComponentResourceKey"/>, and each property is named exactly as its key string. A theme file and the
/// code both refer to a key through this class, so a host overrides one without spelling it. Every key is a brush.
/// </remarks>
public static class NumericUpDownResourceKeys
{
	/// <summary>The background of the field.</summary>
	public static ResourceKey NumericUpDownBackground { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBackground));

	/// <summary>The color of the number.</summary>
	public static ResourceKey NumericUpDownForeground { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownForeground));

	/// <summary>The border of the field.</summary>
	public static ResourceKey NumericUpDownBorderBrush { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBorderBrush));

	/// <summary>The border of the field while the pointer is over it.</summary>
	public static ResourceKey NumericUpDownBorderBrushHover { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBorderBrushHover));

	/// <summary>The border of the field while it holds the keyboard focus.</summary>
	public static ResourceKey NumericUpDownBorderBrushFocused { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBorderBrushFocused));

	/// <summary>The border of the field while a drag to scrub is in progress.</summary>
	public static ResourceKey NumericUpDownBorderBrushScrubbing { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBorderBrushScrubbing));

	/// <summary>The background of a disabled field.</summary>
	public static ResourceKey NumericUpDownBackgroundDisabled { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBackgroundDisabled));

	/// <summary>The color of the number of a disabled field.</summary>
	public static ResourceKey NumericUpDownForegroundDisabled { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownForegroundDisabled));

	/// <summary>The border of a disabled field.</summary>
	public static ResourceKey NumericUpDownBorderBrushDisabled { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownBorderBrushDisabled));

	/// <summary>The background of the two spinner buttons.</summary>
	public static ResourceKey NumericUpDownSpinnerBackground { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerBackground));

	/// <summary>The background of a spinner button while the pointer is over it.</summary>
	public static ResourceKey NumericUpDownSpinnerBackgroundHover { get; } =
		Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerBackgroundHover));

	/// <summary>The background of a spinner button while it is pressed.</summary>
	public static ResourceKey NumericUpDownSpinnerBackgroundPressed { get; } =
		Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerBackgroundPressed));

	/// <summary>The color of the arrow of a spinner button.</summary>
	public static ResourceKey NumericUpDownSpinnerForeground { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerForeground));

	/// <summary>The color of the arrow of a spinner button while the pointer is over it or it is pressed.</summary>
	public static ResourceKey NumericUpDownSpinnerForegroundHover { get; } =
		Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerForegroundHover));

	/// <summary>The color of the arrow of a spinner button that cannot step further.</summary>
	public static ResourceKey NumericUpDownSpinnerForegroundDisabled { get; } =
		Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerForegroundDisabled));

	/// <summary>The line between the number and the spinner buttons, and between the two buttons.</summary>
	public static ResourceKey NumericUpDownSpinnerBorderBrush { get; } = Create(typeof(NumericUpDown), nameof(NumericUpDownSpinnerBorderBrush));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.NumericUpDown.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.NumericUpDown.Wpf;component/Themes/Dark.xaml");

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

		return new ComponentResourceKey(owner, id);
	}
}
