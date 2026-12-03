#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using static Nickelony.CodeKit.TextMate.Avalonia.Tests.TextMateRunStyleTestHelpers;

namespace Nickelony.CodeKit.TextMate.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using static Nickelony.CodeKit.TextMate.Wpf.Tests.TextMateRunStyleTestHelpers;

namespace Nickelony.CodeKit.TextMate.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the grammar of a language names the lines that begin inside a multi-line string, which a conversion
/// of indentation must not change.
/// </summary>
[STATestClass]
public sealed class TextMateHighlightingSessionStringLinesTests
{
	[TestMethod]
	[DataRow("lua", "local s = [[\n\tfirst\n\tsecond]]\nreturn s\n", new[] { 2, 3 }, DisplayName = "Lua long string")]
	[DataRow("csharp", "var s = @\"a\n\tb\n\tc\";\nreturn;\n", new[] { 2, 3 }, DisplayName = "C# verbatim string")]
	[DataRow("csharp", "var s = \"\"\"\n\ttext\n\t\"\"\";\nx();\n", new[] { 2, 3 }, DisplayName = "C# raw string")]
	[DataRow("csharp", "var s = $@\"a\n\t{x}\n\tc\";\nx();\n", new[] { 2, 3 }, DisplayName = "C# interpolated verbatim string")]
	[DataRow("python", "def f():\n\t\"\"\"doc\n\tmore\n\t\"\"\"\n\treturn 1\n", new[] { 3, 4 }, DisplayName = "Python docstring")]
	[DataRow("javascript", "const s = `a\n\tb`;\nx();\n", new[] { 2 }, DisplayName = "JavaScript template literal")]
	[DataRow("json", "{\n\t\"a\": [1, 2],\n\t\"b\": \"x\"\n}\n", new int[0], DisplayName = "JSON without a multi-line string")]
	[DataRow("lua", "local s = 'a'\n\tlocal t = 1\n--[[ comment\n\tstill ]]\n", new int[0], DisplayName = "Lua comment is no string")]
	public void GetLineNumbersInsideStrings_OfADocument_NamesTheLinesThatBeginInsideAString(string language, string text, int[] expected)
	{
		var editor = new TextEditor { Document = new TextDocument(text) };
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar(language), new TextMateTokenTheme());

		try
		{
			WaitForTokenization(session.Model, session.LineList);

			IReadOnlySet<int>? lines = session.GetLineNumbersInsideStrings();

			Assert.IsNotNull(lines);
			Assert.AreSequenceEqual(expected, lines.Order());
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void GetLineNumbersInsideStrings_AfterTheStringWasClosed_LeavesTheLinesBehindIt()
	{
		var editor = new TextEditor { Document = new TextDocument("local s = [[\n\tfirst]]\n\tlocal t = 1\n") };
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		try
		{
			WaitForTokenization(session.Model, session.LineList);
			Assert.AreSequenceEqual([2], session.GetLineNumbersInsideStrings()!.Order());
		}
		finally
		{
			session.Dispose();
		}
	}

	[TestMethod]
	public void GetLineNumbersInsideStrings_AfterDisposal_ReturnsNull()
	{
		var editor = new TextEditor { Document = new TextDocument("local s = [[\n\tfirst]]\n") };
		var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

		session.Dispose();

		Assert.IsNull(session.GetLineNumbersInsideStrings());
	}
}
