using System.Globalization;
using System.Windows;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// Verifies the shorthand grammar against what the <c>ColumnDefinitions</c> string constructor of Avalonia 12.1.3
/// answered for the same text.
/// </summary>
[TestClass]
public sealed class GridLengthListTests
{
	private static string Describe(string text)
	{
		try
		{
			IReadOnlyList<GridLength> lengths = GridLengthList.Parse(text);
			return $"{string.Join(',', lengths.Select(Describe))} ({lengths.Count})";
		}
		catch (Exception exception)
		{
			return exception.GetType().Name;
		}
	}

	private static string Describe(GridLength length) =>
		length.IsAuto ? "Auto" : length.Value.ToString(CultureInfo.InvariantCulture) + (length.IsStar ? "*" : string.Empty);

	[TestMethod]
	[DataRow("Auto,*,2*,32", "Auto,1*,2*,32 (4)")]
	[DataRow("auto, *", "Auto,1* (2)")]
	[DataRow("AUTO *", "Auto,1* (2)")]
	[DataRow("  Auto  ,  *  ", "Auto,1* (2)")]
	[DataRow("", " (0)")]
	[DataRow("   ", " (0)")]
	[DataRow("*", "1* (1)")]
	[DataRow("2.5*", "2.5* (1)")]
	[DataRow(".5*", "0.5* (1)")]
	[DataRow("* ", "1* (1)")]
	[DataRow("2 *", "2,1* (2)")]
	[DataRow("1e2", "100 (1)")]
	[DataRow("+5", "5 (1)")]
	[DataRow("0", "0 (1)")]
	[DataRow("0*", "0* (1)")]
	[DataRow("1,5", "1,5 (2)")]
	[DataRow("Auto\t*\n3", "Auto,1*,3 (3)")]
	public void AValidListReadsAsAvaloniaReadsIt(string text, string expected) => Assert.AreEqual(expected, Describe(text));

	[TestMethod]
	[DataRow("-1", nameof(ArgumentException))]
	[DataRow("-1*", nameof(ArgumentException))]
	[DataRow("NaN", nameof(ArgumentException))]
	[DataRow("Infinity", nameof(ArgumentException))]
	[DataRow("5px", nameof(FormatException))]
	[DataRow("Auto,,*", nameof(FormatException))]
	[DataRow(",Auto", nameof(FormatException))]
	[DataRow("Auto,", nameof(FormatException))]
	[DataRow("Auto, ,*", nameof(FormatException))]
	[DataRow("Auto;*", nameof(FormatException))]
	[DataRow("AUTO*", nameof(FormatException))]
	[DataRow("2**", nameof(FormatException))]
	[DataRow("1_000", nameof(FormatException))]
	[DataRow("0x10", nameof(FormatException))]
	[DataRow("٣", nameof(FormatException))]
	[DataRow("*2", nameof(FormatException))]
	public void AnInvalidListThrowsAsAvaloniaThrows(string text, string expectedException) => Assert.AreEqual(expectedException, Describe(text));

	[TestMethod]
	public void NumbersUseTheInvariantCultureWhateverTheCurrentCultureIs()
	{
		CultureInfo previous = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
			Assert.AreEqual("2.5* (1)", Describe("2.5*"));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}
}
