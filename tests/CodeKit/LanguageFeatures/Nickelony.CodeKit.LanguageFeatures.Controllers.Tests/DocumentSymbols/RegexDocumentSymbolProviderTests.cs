using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies the outline that the provider builds from the regular expressions of a host.</summary>
[TestClass]
public sealed partial class RegexDocumentSymbolProviderTests
{
	private static readonly RegexSymbolRule s_functions = new(LuaFunction(), DocumentSymbolKind.Function);
	private static readonly RegexSymbolRule s_headings = new(MarkdownHeading(), DocumentSymbolKind.String);

	private static async Task<IReadOnlyList<DocumentSymbol>> SymbolsAsync(
		string text,
		IReadOnlyList<RegexSymbolRule> rules,
		bool nestByIndentation = false
	)
	{
		var provider = new RegexDocumentSymbolProvider(rules, nestByIndentation);
		IReadOnlyList<DocumentSymbol>? symbols = await provider.GetDocumentSymbolsAsync(new DocumentSymbolRequest(TestDocumentUris.NonFile, text));

		return symbols ?? throw new InvalidOperationException("The provider answered nothing.");
	}

	[TestMethod]
	public async Task EveryMatch_IsASymbolWithItsNameKindDetailAndRanges()
	{
		const string text = "local function greet(name)\n  return name\nend\n";

		DocumentSymbol symbol = Assert.ContainsSingle(await SymbolsAsync(text, [s_functions]));

		Assert.AreEqual("greet", symbol.Name);
		Assert.AreEqual(DocumentSymbolKind.Function, symbol.Kind);
		Assert.AreEqual("name", symbol.Detail);
		Assert.AreEqual("greet", symbol.SelectionRange!.Value.GetText(text));
		Assert.AreEqual(0, symbol.Range!.Value.Offset);
	}

	[TestMethod]
	public async Task TheRangeOfASymbol_RunsToTheStartOfTheNextSymbolAndLeavesTheBlankLinesOut()
	{
		const string text = "function a()\n  x\nend\n\nfunction b()\n  y\nend\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_functions]);

		Assert.AreEqual("function a()\n  x\nend", symbols[0].Range!.Value.GetText(text));
		Assert.AreEqual("function b()\n  y\nend", symbols[1].Range!.Value.GetText(text));
	}

	[TestMethod]
	public async Task ALevelGroup_NestsTheSymbolsLikeHeadings()
	{
		const string text = "# One\ntext\n## Two\n### Three\n## Four\n# Five\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_headings]);

		Assert.AreSequenceEqual(["One", "Five"], [.. symbols.Select(symbol => symbol.Name)]);
		Assert.AreSequenceEqual(["Two", "Four"], [.. symbols[0].Children.Select(symbol => symbol.Name)]);
		Assert.AreSequenceEqual(["Three"], [.. symbols[0].Children[0].Children.Select(symbol => symbol.Name)]);

		// A section runs to the next heading that is not deeper, and holds the sections inside it.
		Assert.AreEqual("# One\ntext\n## Two\n### Three\n## Four", symbols[0].Range!.Value.GetText(text));
		Assert.AreEqual("## Two\n### Three", symbols[0].Children[0].Range!.Value.GetText(text));
	}

	[TestMethod]
	public async Task WithNoLevelAndNoIndentationNesting_TheSymbolsAreAFlatList()
	{
		const string text = "function a()\n  function b()\n  end\nend\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_functions]);

		Assert.AreSequenceEqual(["a", "b"], [.. symbols.Select(symbol => symbol.Name)]);
		Assert.IsTrue(symbols.All(symbol => symbol.Children.Count == 0));
	}

	[TestMethod]
	public async Task WithIndentationNesting_ADeeperSymbolIsAChild()
	{
		const string text = "function a()\n  function b()\n  end\nend\nfunction c()\nend\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_functions], nestByIndentation: true);

		Assert.AreSequenceEqual(["a", "c"], [.. symbols.Select(symbol => symbol.Name)]);
		Assert.AreSequenceEqual(["b"], [.. symbols[0].Children.Select(symbol => symbol.Name)]);

		Assert.AreEqual("function a()\n  function b()\n  end\nend", symbols[0].Range!.Value.GetText(text));
	}

	[TestMethod]
	public async Task ATabCountsAsALevel_WhenNestingByIndentation()
	{
		const string text = "class A\n\tdef b\n\t\tdef c\n\tdef d\n";
		var rule = new RegexSymbolRule(ClassOrDef(), DocumentSymbolKind.Method);

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [rule], nestByIndentation: true);

		Assert.AreSequenceEqual(["b", "d"], [.. symbols[0].Children.Select(symbol => symbol.Name)]);
		Assert.AreSequenceEqual(["c"], [.. symbols[0].Children[0].Children.Select(symbol => symbol.Name)]);
	}

	[TestMethod]
	public async Task TheSymbolsOfSeveralRules_ComeInTextOrder()
	{
		const string text = "# Intro\nfunction f()\nend\n# Next\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_functions, s_headings]);

		// A symbol with no level group has depth zero, so the heading after the function is its child.
		Assert.AreSequenceEqual(["Intro", "f"], [.. symbols.Select(symbol => symbol.Name)]);
		Assert.AreSequenceEqual(["Next"], [.. symbols[1].Children.Select(symbol => symbol.Name)]);
	}

	[TestMethod]
	public async Task TwoRulesThatFindOneName_ListItOnceForTheRuleThatComesFirst()
	{
		var variable = new RegexSymbolRule(FunctionName(), DocumentSymbolKind.Variable);

		DocumentSymbol symbol = Assert.ContainsSingle(await SymbolsAsync("function f()\nend\n", [s_functions, variable]));

		Assert.AreEqual(DocumentSymbolKind.Function, symbol.Kind);
	}

	[TestMethod]
	public async Task AMatchWithAnEmptyName_ListsNothing()
	{
		var rule = new RegexSymbolRule(KeyLabel(), DocumentSymbolKind.Key);
		Assert.AreSequenceEqual(["a"], [.. (await SymbolsAsync("a:\n:\n", [rule])).Select(symbol => symbol.Name)]);
	}

	[TestMethod]
	public async Task TheOutline_IsTheWholeOfTheText_ForTheHostToNarrowByName()
	{
		const string text = "function alpha()\nend\nfunction beta()\nend\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_functions]);

		Assert.AreSequenceEqual(["alpha", "beta"], [.. symbols.Select(symbol => symbol.Name)]);
		Assert.AreEqual("beta", Assert.ContainsSingle(DocumentSymbolFilter.FilterByName(symbols, "bet")).Name);
	}

	[TestMethod]
	public async Task ARuleThatRunsPastItsTimeout_ListsTheSymbolsFoundBefore()
	{
		var slow = new RegexSymbolRule(new Regex(@"(?<name>(a+)+)$", RegexOptions.None, TimeSpan.FromMilliseconds(20)), DocumentSymbolKind.Variable);
		Assert.IsEmpty(await SymbolsAsync(new string('a', 60) + "!", [slow]));
	}

	[TestMethod]
	public async Task ATextWithNoMatch_HasNoSymbols() => Assert.IsEmpty(await SymbolsAsync("nothing here\n", [s_functions]));

	[TestMethod]
	public async Task CarriageReturnLines_AreLines()
	{
		const string text = "function a()\r\nend\r\nfunction b()\r\nend\r\n";

		IReadOnlyList<DocumentSymbol> symbols = await SymbolsAsync(text, [s_functions]);

		Assert.AreEqual("function a()\r\nend", symbols[0].Range!.Value.GetText(text));
	}

	[TestMethod]
	public void TheArguments_AreChecked()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new RegexDocumentSymbolProvider(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new RegexDocumentSymbolProvider([null!]));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RegexSymbolRule(null!, DocumentSymbolKind.Function));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RegexSymbolRule(NamedGroupX(), null!));
		Assert.ThrowsExactly<ArgumentException>(() => new RegexSymbolRule(PlainX(), DocumentSymbolKind.Function));
	}

	[TestMethod]
	public async Task ANullRequest_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new RegexDocumentSymbolProvider([s_functions]).GetDocumentSymbolsAsync(null!));

	[TestMethod]
	public async Task ACanceledToken_Cancels()
	{
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			new RegexDocumentSymbolProvider([s_functions]).GetDocumentSymbolsAsync(
				new DocumentSymbolRequest(TestDocumentUris.NonFile, "function f()\nend\n"),
				source.Token
			)
		);
	}

	[GeneratedRegex(@"^\s*(?:local\s+)?function\s+(?<name>[\w.]+)\s*\((?<detail>[^)]*)\)", RegexOptions.Multiline)]
	private static partial Regex LuaFunction();

	[GeneratedRegex(@"^(?<level>#{1,6})\s+(?<name>.+?)\s*$", RegexOptions.Multiline)]
	private static partial Regex MarkdownHeading();

	[GeneratedRegex(@"^\s*(?:class|def)\s+(?<name>\w+)", RegexOptions.Multiline)]
	private static partial Regex ClassOrDef();

	[GeneratedRegex(@"function\s+(?<name>\w+)")]
	private static partial Regex FunctionName();

	[GeneratedRegex(@"^(?<name>\w*):", RegexOptions.Multiline)]
	private static partial Regex KeyLabel();

	[GeneratedRegex("(?<name>x)")]
	private static partial Regex NamedGroupX();

	[GeneratedRegex("x")]
	private static partial Regex PlainX();
}
