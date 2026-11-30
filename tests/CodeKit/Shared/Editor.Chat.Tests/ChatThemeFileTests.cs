#if !AVALONIA
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Markdown.Wpf;

namespace Nickelony.CodeKit.Chat.Wpf.Tests;

/// <summary>
/// Loads the theme files of the chat package with no window, so a build that deselects the interactive tests still
/// catches a pack address that no longer resolves.
/// </summary>
[STATestClass]
public sealed class ChatThemeFileTests
{
	// The pack scheme registers in the static constructor of Application, which a test that reads no window does not reach on its own.
	private static void RegisterPackScheme() => _ = Application.Current;

	[TestMethod]
	public void TheDarkFile_CarriesTheDarkValuesOfTheMarkdownTheme_ThroughItsMergedDictionary()
	{
		RegisterPackScheme();

		var dark = new ResourceDictionary { Source = ChatResourceKeys.DarkThemeUri };

		Assert.HasCount(1, dark.MergedDictionaries);

		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ((SolidColorBrush)dark[ChatResourceKeys.ChatTranscriptViewBackground]).Color);
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ((SolidColorBrush)dark[MarkdownResourceKeys.MarkdownRendererForeground]).Color);
	}
}
#endif // !AVALONIA
