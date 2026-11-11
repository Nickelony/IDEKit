#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the bracket colors of the sample themes and the palette that carries them to the editor.</summary>
[STATestClass]
public sealed class SampleBracketPairsTests
{
	[TestMethod]
	public void EverySampleTheme_HasDistinctBracketColors()
	{
		foreach (SampleTheme theme in SampleThemes.Catalog.Themes)
		{
			Assert.HasCount(3, theme.BracketPairs, theme.Name);
			Assert.HasCount(3, theme.BracketPairs.Distinct().ToArray(), theme.Name);
		}
	}

	[TestMethod]
	public void TheLightAndTheDarkTheme_HaveOtherBracketColors()
	{
		SampleTheme light = SampleThemes.Catalog.GetTheme("Light");
		SampleTheme dark = SampleThemes.Catalog.GetTheme("Dark");

		Assert.IsFalse(light.BracketPairs.Intersect(dark.BracketPairs).Any());
	}

	[TestMethod]
	public void TheVisualPalette_CarriesTheBracketColorsOfItsTheme()
	{
		foreach (SampleTheme theme in SampleThemes.Catalog.Themes)
		{
			var palette = SampleVisualPalettes.Create(theme);

			Assert.HasCount(theme.BracketPairs.Count, palette.BracketPairBrushes!, theme.Name);
			Assert.IsNotNull(palette.UnmatchedBracketBrush, theme.Name);
			Assert.IsNotNull(palette.MatchedBracketBackground, theme.Name);
		}
	}
}
