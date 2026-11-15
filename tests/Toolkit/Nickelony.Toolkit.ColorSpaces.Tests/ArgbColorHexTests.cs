namespace Nickelony.Toolkit.ColorSpaces.Tests;

[TestClass]
public sealed class ArgbColorHexTests
{
	[TestMethod]
	public void ToHex_WritesTheAlphaFirstInUpperCase()
	{
		var color = new ArgbColor(A: 0x80, R: 0xFF, G: 0x88, B: 0x0A);

		Assert.AreEqual("#80FF880A", color.ToHex());
		Assert.AreEqual("#80FF880A", color.ToHex(includeAlpha: true));
	}

	[TestMethod]
	public void ToHex_LeavesTheAlphaOutOnRequest() =>
		Assert.AreEqual("#FF880A", new ArgbColor(A: 0x80, R: 0xFF, G: 0x88, B: 0x0A).ToHex(includeAlpha: false));

	[TestMethod]
	public void ToHex_PadsEachChannelToTwoDigits() =>
		Assert.AreEqual("#01020304", new ArgbColor(A: 1, R: 2, G: 3, B: 4).ToHex());

	[TestMethod]
	public void ToHex_IsReadBackByTryParse()
	{
		for (int value = 0; value < 256; value += 17)
		{
			var color = new ArgbColor(A: (byte)value, R: (byte)(255 - value), G: (byte)value, B: (byte)(value / 2));

			Assert.IsTrue(ArgbColor.TryParse(color.ToHex(), out ArgbColor parsed));
			Assert.AreEqual(color, parsed);

			Assert.IsTrue(ArgbColor.TryParse(color.ToHex(includeAlpha: false), out ArgbColor opaque));
			Assert.AreEqual(color with { A = 255 }, opaque);
		}
	}

	[TestMethod]
	[DataRow("#FFF", false)]
	[DataRow("#FFFF", true)]
	[DataRow("#FFFFFF", false)]
	[DataRow("#80FFFFFF", true)]
	[DataRow("  #80ffffff  ", true)]
	public void TryParse_ReportsWhetherTheTextCarriesAnAlphaChannel(string text, bool expected)
	{
		Assert.IsTrue(ArgbColor.TryParse(text, out _, out bool hasAlpha));
		Assert.AreEqual(expected, hasAlpha);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("FFFFFF")]
	[DataRow("#FFFFF")]
	[DataRow("#GGGGGG")]
	public void TryParse_ReportsNoAlphaAndTheDefaultColorForATextThatIsNoColor(string? text)
	{
		Assert.IsFalse(ArgbColor.TryParse(text, out ArgbColor color, out bool hasAlpha));
		Assert.IsFalse(hasAlpha);
		Assert.AreEqual(default, color);
	}
}
