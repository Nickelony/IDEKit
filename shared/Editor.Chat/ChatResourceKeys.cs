#if AVALONIA
using ResourceKey = string;

namespace Nickelony.CodeKit.Chat.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.CodeKit.Chat.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the chat transcript view, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it. The Markdown inside a message refers to the keys of <c>MarkdownResourceKeys</c> in the
/// Markdown package of the same engine, so a host that switches the theme variant switches both.
/// </remarks>
public static class ChatResourceKeys
{
	/// <summary>The background of the chat transcript view, which shows behind the messages.</summary>
	public static ResourceKey ChatTranscriptViewBackground { get; } = Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewBackground));

	/// <summary>The border brush of the frame of a message.</summary>
	public static ResourceKey ChatTranscriptViewMessageBorderBrush { get; } =
		Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageBorderBrush));

	/// <summary>The background of the frame of a message that the user wrote.</summary>
	public static ResourceKey ChatTranscriptViewUserMessageBackground { get; } =
		Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewUserMessageBackground));

	/// <summary>The background of the frame of a notice that the system wrote.</summary>
	public static ResourceKey ChatTranscriptViewSystemMessageBackground { get; } =
		Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewSystemMessageBackground));

	/// <summary>The thickness of the border of the frame of a message, as a <c>Thickness</c>.</summary>
	public static ResourceKey ChatTranscriptViewMessageBorderThickness { get; } =
		Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageBorderThickness));

	/// <summary>
	/// The space between the border of the frame of a message and its content, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey ChatTranscriptViewMessagePadding { get; } =
		Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessagePadding));

	/// <summary>The corner radius of the frame of a message, as a <c>CornerRadius</c>.</summary>
	public static ResourceKey ChatTranscriptViewMessageCornerRadius { get; } =
		Create(typeof(ChatTranscriptView), nameof(ChatTranscriptViewMessageCornerRadius));

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.Chat.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.CodeKit.Chat.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.CodeKit.Chat.Wpf;component/Themes/Dark.xaml");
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
