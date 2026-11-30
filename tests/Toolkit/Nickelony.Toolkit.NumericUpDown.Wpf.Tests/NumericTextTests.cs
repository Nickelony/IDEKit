using System.Globalization;

namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies how the field writes a number, which text it reads back, and which text a user may type, in several cultures.</summary>
[TestClass]
public sealed class NumericTextTests
{
	private static readonly CultureInfo s_english = CultureInfo.GetCultureInfo("en-US");
	private static readonly CultureInfo s_german = CultureInfo.GetCultureInfo("de-DE");
	private static readonly CultureInfo s_french = CultureInfo.GetCultureInfo("fr-FR");
	private static readonly CultureInfo s_swedish = CultureInfo.GetCultureInfo("sv-SE");

	[TestMethod]
	public void Format_UsesTheDecimalSeparatorOfTheCulture()
	{
		Assert.AreEqual("1234.50", NumericText.Format(1234.5, formatString: null, decimalPlaces: 2, s_english));
		Assert.AreEqual("1234,50", NumericText.Format(1234.5, formatString: null, decimalPlaces: 2, s_german));
		Assert.AreEqual("1234,50", NumericText.Format(1234.5, formatString: null, decimalPlaces: 2, s_french));
	}

	[TestMethod]
	public void Format_WithNoPlacesAndNoFormatStringHidesTheNoiseOfBinaryFractions()
	{
		Assert.AreEqual("0.3", NumericText.Format(0.1 + 0.2, formatString: null, decimalPlaces: -1, s_english));
		Assert.AreEqual("5", NumericText.Format(5.0, formatString: null, decimalPlaces: -1, s_english));
	}

	[TestMethod]
	public void Format_PrefersTheFormatStringToTheDecimalPlaces()
	{
		Assert.AreEqual("5.0", NumericText.Format(5.0, "0.0", decimalPlaces: 3, s_english));
		Assert.AreEqual("1,234.5", NumericText.Format(1234.5, "N1", decimalPlaces: 3, s_english));
	}

	[TestMethod]
	[DataRow("F2", true)]
	[DataRow("0.00", true)]
	[DataRow("N1", true)]
	[DataRow("X2", false)]
	[DataRow("D3", false)]
	public void IsValidFormat_TellsWhetherADoubleAcceptsTheFormat(string format, bool expected)
	{
		Assert.AreEqual(expected, NumericText.IsValidFormat(format));
	}

	[TestMethod]
	public void TryParse_ReadsTheDecimalSeparatorOfTheCulture()
	{
		Assert.IsTrue(NumericText.TryParse("1.5", s_english, out double english));
		Assert.IsTrue(NumericText.TryParse("1,5", s_german, out double german));
		Assert.IsTrue(NumericText.TryParse("1,5", s_french, out double french));

		Assert.AreEqual(1.5, english);
		Assert.AreEqual(1.5, german);
		Assert.AreEqual(1.5, french);
	}

	[TestMethod]
	public void TryParse_DoesNotReadAGroupSeparatorAsPartOfTheNumber()
	{
		// A period groups digits in German, so reading "1.5" as a number would give 15.
		Assert.IsFalse(NumericText.TryParse("1.5", s_german, out _));
		Assert.IsFalse(NumericText.TryParse("1,234", s_english, out _));
	}

	[TestMethod]
	public void TryParse_ReadsAHyphenAsTheMinusOfACultureThatWritesAnotherMinus()
	{
		Assert.IsTrue(NumericText.TryParse("-5", s_swedish, out double hyphen));
		Assert.IsTrue(NumericText.TryParse(s_swedish.NumberFormat.NegativeSign + "5", s_swedish, out double minus));

		Assert.AreEqual(-5.0, hyphen);
		Assert.AreEqual(-5.0, minus);
	}

	[TestMethod]
	[DataRow(" 12 ", 12.0)]
	[DataRow("+3", 3.0)]
	[DataRow("-0.25", -0.25)]
	[DataRow("7.", 7.0)]
	[DataRow(".5", 0.5)]
	public void TryParse_AcceptsWhiteSpaceASignAndALoneSeparator(string text, double expected)
	{
		Assert.IsTrue(NumericText.TryParse(text, s_english, out double value));
		Assert.AreEqual(expected, value);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("  ")]
	[DataRow("abc")]
	[DataRow("1e3")]
	[DataRow("NaN")]
	[DataRow("Infinity")]
	[DataRow("-Infinity")]
	[DataRow("1 2")]
	[DataRow("--1")]
	public void TryParse_RefusesTextThatIsNoFiniteNumber(string? text)
	{
		Assert.IsFalse(NumericText.TryParse(text, s_english, out _));
	}

	[TestMethod]
	public void TryParse_RefusesADigitStringTooLongForADouble()
	{
		Assert.IsFalse(NumericText.TryParse(new string('9', 400), s_english, out _));
	}

	[TestMethod]
	[DataRow("", true)]
	[DataRow("12", true)]
	[DataRow("12.", true)]
	[DataRow(".", true)]
	[DataRow("+", true)]
	[DataRow("+.", true)]
	[DataRow("12a", false)]
	[DataRow("1.2.3", false)]
	[DataRow(",", false)]
	public void IsAcceptableWhileTyping_AllowsTheStartOfANumber(string text, bool expected)
	{
		Assert.AreEqual(expected, NumericText.IsAcceptableWhileTyping(text, s_english, allowNegative: true));
	}

	[TestMethod]
	public void IsAcceptableWhileTyping_AllowsALoneMinusOnlyWhereTheRangeHoldsNegativeNumbers()
	{
		Assert.IsTrue(NumericText.IsAcceptableWhileTyping("-", s_english, allowNegative: true));
		Assert.IsTrue(NumericText.IsAcceptableWhileTyping("-.", s_english, allowNegative: true));
		Assert.IsFalse(NumericText.IsAcceptableWhileTyping("-", s_english, allowNegative: false));
	}

	[TestMethod]
	public void IsAcceptableWhileTyping_UsesTheSeparatorAndTheMinusOfTheCulture()
	{
		Assert.IsTrue(NumericText.IsAcceptableWhileTyping(",", s_german, allowNegative: true));
		Assert.IsFalse(NumericText.IsAcceptableWhileTyping(".", s_german, allowNegative: true));
		Assert.IsTrue(NumericText.IsAcceptableWhileTyping("-", s_swedish, allowNegative: true));
		Assert.IsTrue(NumericText.IsAcceptableWhileTyping(s_swedish.NumberFormat.NegativeSign, s_swedish, allowNegative: true));
	}
}
