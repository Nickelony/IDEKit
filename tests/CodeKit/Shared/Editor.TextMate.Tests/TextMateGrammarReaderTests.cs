using System.IO;

#if AVALONIA

namespace Nickelony.CodeKit.TextMate.Avalonia.Tests;

#else

namespace Nickelony.CodeKit.TextMate.Wpf.Tests;

#endif

/// <summary>Verifies that a grammar file becomes a grammar that tokenizes.</summary>
[TestClass]
public sealed class TextMateGrammarReaderTests
{
	private const string Grammar = """
		{
			"scopeName": "source.sample",
			"patterns": [
				{ "match": "\\b(local|end)\\b", "name": "keyword.control.sample" },
				{ "begin": "--\\[\\[", "end": "\\]\\]", "name": "comment.block.sample" }
			]
		}
		""";

	[TestMethod]
	public void AGrammarFile_GivesAGrammarThatTokenizes()
	{
		using var directory = new TemporaryFolder("grammar-");
		string path = Path.Combine(directory.Path, "sample.tmLanguage.json");
		File.WriteAllText(path, Grammar);

		TextMateGrammarReadResult read = TextMateGrammarReader.ReadFile(path);

		Assert.IsTrue(read.Succeeded);
		Assert.IsNull(read.Exception);
		Assert.IsNull(read.Message);

		var grammar = read.Grammar;
		var tokens = grammar.TokenizeLine("local x").Tokens;

		Assert.AreEqual("source.sample", grammar.GetScopeName());
		Assert.IsTrue(tokens[0].Scopes.Contains("keyword.control.sample"));
		Assert.IsFalse(tokens[^1].Scopes.Contains("keyword.control.sample"));
	}

	[TestMethod]
	public void AMultiLineRule_CarriesItsStateToTheNextLine()
	{
		using var directory = new TemporaryFolder("grammar-");
		string path = Path.Combine(directory.Path, "sample.tmLanguage.json");
		File.WriteAllText(path, Grammar);

		var grammar = TextMateGrammarReader.ReadFile(path).Grammar!;
		var first = grammar.TokenizeLine("--[[ open");
		var second = grammar.TokenizeLine("local still comment", first.RuleStack, TimeSpan.MaxValue);

		Assert.IsTrue(second.Tokens[0].Scopes.Contains("comment.block.sample"));
	}

	[TestMethod]
	public void AMissingFile_IsAFailureWithAFileNotFoundException()
	{
		string path = Path.Combine(Path.GetTempPath(), "no-such-grammar.tmLanguage.json");

		TextMateGrammarReadResult read = TextMateGrammarReader.ReadFile(path);

		Assert.IsFalse(read.Succeeded);
		Assert.IsNull(read.Grammar);
		Assert.IsInstanceOfType<FileNotFoundException>(read.Exception);
		Assert.Contains(path, read.Message);
	}

	[TestMethod]
	public void AFileThatCannotBeRead_IsAFailureWithAnIOException()
	{
		using var directory = new TemporaryFolder("grammar-");
		string path = Path.Combine(directory.Path, "locked.tmLanguage.json");
		File.WriteAllText(path, Grammar);

		using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

		TextMateGrammarReadResult read = TextMateGrammarReader.ReadFile(path);

		Assert.IsFalse(read.Succeeded);
		Assert.IsNull(read.Grammar);
		Assert.IsInstanceOfType<IOException>(read.Exception);
		Assert.Contains(path, read.Message);
	}

	[TestMethod]
	[DataRow("truncated.tmLanguage.json", """{ "scopeName": "source.x", "patterns": [ { "match": "a" """, DisplayName = "TruncatedJson")]
	[DataRow("noscope.tmLanguage.json", """{ "patterns": [] }""", DisplayName = "NoScopeName")]
	[DataRow(
		"plist.tmLanguage",
		"""<?xml version="1.0"?><plist version="1.0"><dict><key>scopeName</key><string>source.x</string></dict></plist>""",
		DisplayName = "PropertyList"
	)]
	[DataRow("empty.tmLanguage.json", "", DisplayName = "EmptyFile")]
	public void AFileThatIsNoGrammar_IsAFailureWithAnInvalidDataException(string fileName, string text)
	{
		using var directory = new TemporaryFolder("grammar-");
		string path = Path.Combine(directory.Path, fileName);
		File.WriteAllText(path, text);

		TextMateGrammarReadResult read = TextMateGrammarReader.ReadFile(path);

		Assert.IsFalse(read.Succeeded);
		Assert.IsNull(read.Grammar);
		Assert.IsInstanceOfType<InvalidDataException>(read.Exception);
		Assert.Contains(fileName, read.Message);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("  ")]
	public void ABlankPath_Throws(string? path) => Assert.Throws<ArgumentException>(() => TextMateGrammarReader.ReadFile(path!));
}
