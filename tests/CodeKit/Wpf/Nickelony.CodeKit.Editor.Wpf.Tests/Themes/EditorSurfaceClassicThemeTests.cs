using System.Windows;
using System.Windows.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Pins the high-contrast look of the editor: the Classic dictionary reads the system colors, selects with the system highlight and its text
/// color, and keeps the translucent tints at a strength where the window text still reads on them.
/// </summary>
[STATestClass]
public sealed class EditorSurfaceClassicThemeTests
{
	private static ResourceDictionary Load(string name) =>
		new() { Source = new Uri($"pack://application:,,,/Nickelony.CodeKit.Editor.Wpf;component/Themes/{name}.xaml") };

	[TestMethod]
	public void TheSelection_InClassic_IsTheOpaqueSystemHighlightWithItsTextColor()
	{
		ResourceDictionary classic = Load("Classic");

		var fill = (SolidColorBrush)classic[EditorResourceKeys.EditorSurfaceSelectionBrush];
		var text = (SolidColorBrush)classic[EditorResourceKeys.EditorSurfaceSelectionForeground];

		Assert.AreEqual(SystemColors.HighlightColor, fill.Color);
		Assert.AreEqual(1.0, fill.Opacity);
		Assert.AreEqual(SystemColors.HighlightTextColor, text.Color);
	}

	[TestMethod]
	[DataRow("Light")]
	[DataRow("Dark")]
	public void TheSelection_InLightAndDark_KeepsTheSyntaxColors(string variant) =>
		Assert.IsNull(Load(variant)[EditorResourceKeys.EditorSurfaceSelectionForeground]);

	[TestMethod]
	public void TheDiffTints_InClassic_AreTheHighlightAndTheWindowText_AtMostAsStrongAsTheTextStillReads()
	{
		ResourceDictionary classic = Load("Classic");

		var addedLine = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelAddedLineBrush];
		var addedWord = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelAddedWordBrush];
		var removedLine = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelRemovedLineBrush];
		var removedWord = (SolidColorBrush)classic[EditorResourceKeys.DiffPanelRemovedWordBrush];

		Assert.AreEqual(SystemColors.HighlightColor, addedLine.Color);
		Assert.AreEqual(SystemColors.HighlightColor, addedWord.Color);
		Assert.AreEqual(SystemColors.WindowTextColor, removedLine.Color);
		Assert.AreEqual(SystemColors.WindowTextColor, removedWord.Color);

		// Below 0.4 a fill differs from the window by under 3:1 in a black theme, and above 0.6 the window text drops under 4.5:1 on it.
		foreach (SolidColorBrush tint in new[] { addedLine, addedWord, removedLine, removedWord })
			Assert.IsTrue(tint.Opacity is >= 0.4 and <= 0.6, $"{tint.Opacity}");

		Assert.IsLessThan(addedWord.Opacity, addedLine.Opacity);
		Assert.IsLessThan(removedWord.Opacity, removedLine.Opacity);
	}
}
