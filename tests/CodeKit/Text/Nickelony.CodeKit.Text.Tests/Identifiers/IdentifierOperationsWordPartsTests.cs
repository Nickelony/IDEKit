namespace Nickelony.CodeKit.Text.Tests;

/// <summary>
/// Verifies the hump and separator boundaries that <see cref="IdentifierOperations.FindWordParts"/> reports.
/// </summary>
[TestClass]
public sealed class IdentifierOperationsWordPartsTests
{
	private static string[] Split(string text) => [.. IdentifierOperations.FindWordParts(text).Select(range => range.GetText(text))];

	[TestMethod]
	[DataRow("fooBarBaz", "foo|Bar|Baz")]
	[DataRow("FooBar", "Foo|Bar")]
	[DataRow("HTMLParser", "HTML|Parser")]
	[DataRow("getHTTPResponse", "get|HTTP|Response")]
	[DataRow("ABCd", "AB|Cd")]
	[DataRow("iPhone", "i|Phone")]
	[DataRow("FOO_BAR", "FOO|BAR")]
	[DataRow("snake_case-name x", "snake|case|name|x")]
	[DataRow("foo2Bar", "foo2|Bar")]
	[DataRow("HTML5Parser", "HTML5|Parser")]
	[DataRow("getHTTPResponse2Json", "get|HTTP|Response2|Json")]
	[DataRow("2Bar", "2|Bar")]
	[DataRow("v2beta", "v2beta")]
	[DataRow("ÄpfelSaft", "Äpfel|Saft")]
	[DataRow("日本語Foo", "日本語Foo")]
	[DataRow("A", "A")]
	[DataRow("ID", "ID")]
	[DataRow("__init__", "init")]
	[DataRow("a.b(c)", "a|b|c")]
	public void FindWordParts_SplitsAtHumpsAndSeparators(string text, string expected) => Assert.AreEqual(expected, string.Join('|', Split(text)));

	[TestMethod]
	[DataRow("")]
	[DataRow("___")]
	[DataRow(" - ")]
	public void FindWordParts_OfTextWithNoLetterOrDigit_ReportsNoWord(string text) => Assert.IsEmpty(IdentifierOperations.FindWordParts(text));

	[TestMethod]
	public void FindWordParts_ReportsTheRangeOfEachWordInTheText()
	{
		IReadOnlyList<TextRange> parts = IdentifierOperations.FindWordParts("a_fooBar");
		Assert.AreSequenceEqual([new TextRange(0, 1), new TextRange(2, 3), new TextRange(5, 3)], parts);
	}

	[TestMethod]
	public void FindWordParts_WithoutText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => IdentifierOperations.FindWordParts(null!));
}
