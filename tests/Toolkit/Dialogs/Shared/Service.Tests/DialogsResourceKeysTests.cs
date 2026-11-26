#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies that the frame takes its look from the keys of the dialog theme, from one source for both toolkits.</summary>
[STATestClass]
public sealed class DialogsResourceKeysTests
{
	[TestMethod]
	public void TheKeys_AreNamedForTheirOwnerAndTheValueTheyStyle()
	{
		Assert.AreEqual("DialogFrameBackground", NameOf(DialogsResourceKeys.DialogFrameBackground));
		Assert.AreEqual("DialogFrameForeground", NameOf(DialogsResourceKeys.DialogFrameForeground));
		Assert.AreEqual("DialogFrameButtonRowBackground", NameOf(DialogsResourceKeys.DialogFrameButtonRowBackground));
		Assert.AreEqual("DialogFrameButtonRowBorderBrush", NameOf(DialogsResourceKeys.DialogFrameButtonRowBorderBrush));
		Assert.AreEqual("DialogFrameButtonRowPadding", NameOf(DialogsResourceKeys.DialogFrameButtonRowPadding));
	}

	[TestMethod]
	public void TheFrame_TakesItsBackgroundFromTheLightTheme_AndFromTheDarkThemeWhenTheHostChoosesIt()
	{
		Window window = DialogTestHelpers.ShowOwner();

		try
		{
			var frame = new DialogFrame();

			window.Content = frame;

			DialogTestHelpers.Pump(window);

			Assert.AreEqual("#F0F0F0", ColorOf(frame.Background));

			UseDark(window);

			DialogTestHelpers.Pump(window);

			Assert.AreEqual("#333337", ColorOf(frame.Background));
		}
		finally
		{
			window.Close();
		}
	}

	private static string ColorOf(object? brush)
	{
		Color color = ((SolidColorBrush)brush!).Color;

		return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
	}

	private static void UseDark(Window window)
	{
#if AVALONIA
		window.RequestedThemeVariant = ThemeVariant.Dark;
#else
		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = DialogsResourceKeys.DarkThemeUri });
#endif // AVALONIA
	}

	private static string NameOf(object key) =>
#if AVALONIA
		(string)key;
#else
		(string)((ComponentResourceKey)key).ResourceId;
#endif // AVALONIA
}
