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
		using var directory = new TemporaryDirectory("grammar-");
		string path = Path.Combine(directory.Path, "sample.tmLanguage.json");
		File.WriteAllText(path, Grammar);

		var grammar = TextMateGrammarReader.ReadFile(path);
		var tokens = grammar.TokenizeLine("local x").Tokens;

		Assert.AreEqual("source.sample", grammar.GetScopeName());
		Assert.IsTrue(tokens[0].Scopes.Contains("keyword.control.sample"));
		Assert.IsFalse(tokens[^1].Scopes.Contains("keyword.control.sample"));
	}

	[TestMethod]
	public void AMultiLineRule_CarriesItsStateToTheNextLine()
	{
		using var directory = new TemporaryDirectory("grammar-");
		string path = Path.Combine(directory.Path, "sample.tmLanguage.json");
		File.WriteAllText(path, Grammar);

		var grammar = TextMateGrammarReader.ReadFile(path);
		var first = grammar.TokenizeLine("--[[ open");
		var second = grammar.TokenizeLine("local still comment", first.RuleStack, TimeSpan.MaxValue);

		Assert.IsTrue(second.Tokens[0].Scopes.Contains("comment.block.sample"));
	}

	[TestMethod]
	public void AMissingFile_Throws()
	{
		Assert.ThrowsExactly<FileNotFoundException>(() =>
			TextMateGrammarReader.ReadFile(Path.Combine(Path.GetTempPath(), "no-such-grammar.tmLanguage.json"))
		);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("  ")]
	public void ABlankPath_Throws(string? path) => Assert.Throws<ArgumentException>(() => TextMateGrammarReader.ReadFile(path!));
}
