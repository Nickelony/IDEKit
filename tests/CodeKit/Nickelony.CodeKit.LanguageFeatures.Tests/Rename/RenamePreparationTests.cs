using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class RenamePreparationTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	[DataRow(-1, DisplayName = "NegativeOffset")]
	[DataRow(5, DisplayName = "BeyondTextLength")]
	public void Request_SymbolOffsetOutOfRange_Throws(int symbolOffset) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RenamePreparationRequest(DocumentUri, documentText: "text", symbolOffset));

	[TestMethod]
	public void Request_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreparationRequest(null!, documentText: "text", symbolOffset: 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreparationRequest(DocumentUri, documentText: null!, symbolOffset: 0));
	}

	[TestMethod]
	public void Request_StoresTheRequestValues()
	{
		var request = new RenamePreparationRequest(DocumentUri, documentText: "text", symbolOffset: 4);

		Assert.AreEqual("text", request.DocumentText);
		Assert.AreEqual(4, request.SymbolOffset);
	}

	[TestMethod]
	public void Constructor_NullPlaceholder_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreparation(default, placeholder: null!));

	[TestMethod]
	[DataRow(6, DisplayName = "Inside the word")]
	[DataRow(5, DisplayName = "At the start")]
	[DataRow(10, DisplayName = "After the word")]
	public void FromWordAt_AnOffsetOnOrNextToAWord_DescribesThatWord(int offset)
	{
		RenamePreparation? preparation = RenamePreparation.FromWordAt("let  total = 1", offset);

		Assert.IsNotNull(preparation);
		Assert.AreEqual("total", preparation.Placeholder);
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 5), new TextPosition(0, 10)), preparation.Range);
	}

	[TestMethod]
	public void FromWordAt_AWordOnALaterLine_PlacesTheRangeOnThatLine()
	{
		RenamePreparation? preparation = RenamePreparation.FromWordAt("one\r\ntwo_2 three", 6);

		Assert.IsNotNull(preparation);
		Assert.AreEqual("two_2", preparation.Placeholder);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 5)), preparation.Range);
	}

	[TestMethod]
	[DataRow("", 0, DisplayName = "Empty text")]
	[DataRow("   ", 1, DisplayName = "Only blanks")]
	[DataRow("a  +  b", 3, DisplayName = "Between operators")]
	public void FromWordAt_AnOffsetOnNoWord_ReturnsNull(string text, int offset) => Assert.IsNull(RenamePreparation.FromWordAt(text, offset));

	[TestMethod]
	public void FromWordAt_NullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => RenamePreparation.FromWordAt(null!, 0));
}
