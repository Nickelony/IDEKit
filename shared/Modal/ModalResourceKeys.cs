#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.Modal.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the modal theme, and the addresses of the theme files.</summary>
/// <remarks>
/// <para>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it.
/// </para>
/// <para>
/// A WPF host defines the style of the modal window under <c>ModalWindowStyle</c>, and the theme leaves it undefined.
/// An Avalonia host styles the class <c>ModalWindowStyleClass</c> instead.
/// </para>
/// </remarks>
public static class ModalResourceKeys
{
	/// <summary>
	/// The brush that dims the owner window behind an overlay; it is translucent so the owner stays readable.
	/// </summary>
	public static ResourceKey ModalOverlayBackground { get; } = Create(typeof(ModalOverlay), nameof(ModalOverlayBackground));

	/// <summary>The background of the frame and the caption of an overlay.</summary>
	public static ResourceKey ModalOverlayFrameBackground { get; } = Create(typeof(ModalOverlay), nameof(ModalOverlayFrameBackground));

	/// <summary>The border brush of the frame of an overlay.</summary>
	public static ResourceKey ModalOverlayFrameBorderBrush { get; } = Create(typeof(ModalOverlay), nameof(ModalOverlayFrameBorderBrush));

	/// <summary>The text color of the caption of an overlay.</summary>
	public static ResourceKey ModalOverlayCaptionForeground { get; } = Create(typeof(ModalOverlay), nameof(ModalOverlayCaptionForeground));

#if AVALONIA
	/// <summary>
	/// The style class that a modal window carries, which a host styles to restyle the window; the theme styles none.
	/// </summary>
	public static string ModalWindowStyleClass { get; } = "nickelony-modal-window";

	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.Modal.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The style of a modal window, which a host defines to restyle the window, because an implicit style
	/// for <c>Window</c> never reaches a derived type; the theme defines none.
	/// </summary>
	public static ResourceKey ModalWindowStyle { get; } = Create(typeof(ModalWindow), nameof(ModalWindowStyle));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.Modal.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.Modal.Wpf;component/Themes/Dark.xaml");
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
