namespace Nickelony.Toolkit.ColorPicker.Tests;

/// <summary>
/// Verifies the texts of the picker: the defaults are English, a text is replaced with a <c>with</c> expression,
/// and a text refuses <see langword="null"/>.
/// </summary>
[TestClass]
public sealed class ColorPickerLabelsTests
{
	[TestMethod]
	public void TheDefaults_AreTheEnglishTexts()
	{
		ColorPickerLabels labels = ColorPickerLabels.Default;

		Assert.AreEqual("Hex", labels.Hex);
		Assert.AreEqual("R", labels.Red);
		Assert.AreEqual("G", labels.Green);
		Assert.AreEqual("B", labels.Blue);
		Assert.AreEqual("A", labels.Alpha);
		Assert.AreEqual("Red", labels.RedName);
		Assert.AreEqual("Green", labels.GreenName);
		Assert.AreEqual("Blue", labels.BlueName);
		Assert.AreEqual("Alpha", labels.AlphaName);
		Assert.AreEqual("Hue", labels.Hue);
		Assert.AreEqual("Intensity", labels.Intensity);
		Assert.AreEqual("Saturation and value", labels.Square);
		Assert.AreEqual("Recent", labels.Recent);
		Assert.AreEqual("Color swatches", labels.SwatchGrid);
		Assert.AreEqual("Empty", labels.EmptySwatch);
		Assert.AreEqual("Color", labels.ColorButton);
		Assert.AreEqual("Details", labels.Details);
		Assert.AreEqual("OK", labels.Accept);
		Assert.AreEqual("Cancel", labels.Cancel);
	}

	[TestMethod]
	public void AWithExpression_ReplacesOneTextAndLeavesTheOthers()
	{
		ColorPickerLabels labels = ColorPickerLabels.Default with { Recent = "Zuletzt", Accept = "Anwenden" };

		Assert.AreEqual("Zuletzt", labels.Recent);
		Assert.AreEqual("Anwenden", labels.Accept);
		Assert.AreEqual("Hex", labels.Hex);
		Assert.AreEqual("Recent", ColorPickerLabels.Default.Recent);
	}

	[TestMethod]
	public void EveryText_RefusesNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Hex = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Red = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Green = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Blue = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Alpha = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { RedName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { GreenName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { BlueName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { AlphaName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Hue = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Intensity = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Square = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Recent = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { SwatchGrid = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { EmptySwatch = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { ColorButton = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Details = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Accept = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => ColorPickerLabels.Default with { Cancel = null! });
	}
}
