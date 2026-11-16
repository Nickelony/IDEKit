using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ServerPositionMapperTests
{
	private static readonly DocumentUri s_document = TestDocumentUris.Of(TestPaths.Script("mapper.cs"));

	// The server ends the first line at the next-line character, so it counts three lines where the host counts two.
	private static readonly string s_text = "// note" + (char)0x85 + "int a;\r\nint b;";

	[TestMethod]
	public void ToHost_ForAServerThatCountsLikeTheHost_ReturnsTheRangeUnchanged()
	{
		var range = new TextPositionRange(new TextPosition(2, 1), new TextPosition(2, 3));
		Assert.AreEqual(range, ServerPositionMapper.None.Begin().ToHost(s_document, range));
	}

	[TestMethod]
	public void ToHost_ForAnEndOfLineSeparator_MovesThePositionsOntoTheHostsLines()
	{
		var mapper = new ServerPositionMapper(LineTerminatorMode.Unicode, _ => s_text);
		var range = new TextPositionRange(new TextPosition(1, 4), new TextPosition(2, 5));

		TextPositionRange host = mapper.Begin().ToHost(s_document, range);

		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 12), new TextPosition(1, 5)), host);
	}

	[TestMethod]
	public void ToHost_ForADocumentWhoseTextTheProviderLacks_ReturnsTheRangeUnchanged()
	{
		var mapper = new ServerPositionMapper(LineTerminatorMode.Unicode, _ => null);
		var range = new TextPositionRange(new TextPosition(1, 4), new TextPosition(1, 5));

		Assert.AreEqual(range, mapper.Begin().ToHost(s_document, range));
	}

	[TestMethod]
	public void ToHost_ReadsTheTextOfADocumentOncePerPass()
	{
		int reads = 0;

		var mapper = new ServerPositionMapper(
			LineTerminatorMode.Unicode,

			_ =>
			{
				reads++;
				return s_text;
			}
		);

		ServerLineMapCache translation = mapper.Begin();
		var range = new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 1));

		translation.ToHost(s_document, range);
		translation.ToHost(s_document, range);

		Assert.AreEqual(1, reads);
	}
}
