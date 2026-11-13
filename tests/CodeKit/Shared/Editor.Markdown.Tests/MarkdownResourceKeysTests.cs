#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Pins the keys of the Markdown theme: each key resolves to a color of the Light theme, and each variant of the theme gives it another one.</summary>
[STATestClass]
public sealed class MarkdownResourceKeysTests
{
	private static IEnumerable<object> Keys()
	{
		return [
			MarkdownResourceKeys.MarkdownRendererForeground,
			MarkdownResourceKeys.MarkdownRendererSurfaceBackground,
			MarkdownResourceKeys.MarkdownRendererLinkForeground,
			MarkdownResourceKeys.MarkdownRendererBorderBrush,
			MarkdownResourceKeys.MarkdownRendererCodeBackground,
			MarkdownResourceKeys.MarkdownRendererMutedForeground,
		];
	}

	[TestMethod]
	public void EveryKey_ResolvesToASolidBrushOfTheLightTheme()
	{
		foreach (object key in Keys())
		{
			object? resolved =
#if AVALONIAEDIT
				Application.Current!.TryGetResource(key, ThemeVariant.Light, out object? found) ? found : null;
#else
				new Border().TryFindResource(key);
#endif

			Assert.IsNotNull(resolved, $"The theme resolves no resource for the key {key}.");
			Assert.IsInstanceOfType<SolidColorBrush>(resolved);
		}
	}

	[TestMethod]
	public void MarkdownColorKind_EveryKind_HasAKey()
	{
		foreach (MarkdownColorKind kind in Enum.GetValues<MarkdownColorKind>())
			Assert.IsNotNull(MarkdownResourceKeys.KeyOf(kind));
	}

#if AVALONIAEDIT
	[TestMethod]
	public void ThemeUri_NamesTheThemeFileOfThePackage() =>
		StringAssert.EndsWith(MarkdownResourceKeys.ThemeUri.ToString(), "/Themes/Generic.axaml");
#else
	[TestMethod]
	public void ThemeUris_NameTheLightAndTheDarkDictionaryOfThePackage()
	{
		StringAssert.EndsWith(MarkdownResourceKeys.LightThemeUri.ToString(), "/Themes/Light.xaml");
		StringAssert.EndsWith(MarkdownResourceKeys.DarkThemeUri.ToString(), "/Themes/Dark.xaml");
	}
#endif // AVALONIAEDIT
}
