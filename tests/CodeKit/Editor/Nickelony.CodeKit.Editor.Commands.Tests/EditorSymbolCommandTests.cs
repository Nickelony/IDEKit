using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the queries that list the symbols of a document and search the symbols
/// of the workspace: the positions of the answer, the cut, the filter the provider receives, the range a resolver adds,
/// the wait for a server that loads, and the folders that bound the paths.
/// </summary>
[TestClass]
public sealed class EditorSymbolCommandTests
{
	private const string Text = "local a = 1\nfunction greet()\n  return a\nend\n";

	private static readonly string s_path = TestPaths.Script("symbols.lua");
	private static readonly string s_otherPath = TestPaths.Script("other.lua");

	private static readonly DocumentUri s_document = TestDocumentUris.Of(s_path);
	private static readonly DocumentUri s_other = TestDocumentUris.Of(s_otherPath);

	private static DocumentSymbol Symbol(string name, DocumentSymbolKind kind, int offset, int length, params DocumentSymbol[] children)
	{
		return new(name, kind, range: new TextRange(offset, length), selectionRange: new TextRange(offset, Math.Min(length, name.Length)))
		{
			Children = children,
		};
	}

	private static WorkspaceSymbol Located(string name, DocumentUri uri, TextPositionRange? range = null) =>
		new(name, DocumentSymbolKind.Function, new WorkspaceSymbolLocation(uri, range));

	private static TextPositionRange Range(int line, int start, int end) => new(new TextPosition(line, start), new TextPosition(line, end));

	[TestMethod]
	public void CreateCommands_WithoutTheSymbolHooks_LeavesTheSymbolCommandsOut()
	{
		using var without = new EditorCommandTestHost();

		using var workspaceOnly = new EditorCommandTestHost(workspaceSymbolProviders: () => []);

		using var both = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>(Text),
			symbolProviderFor: _ => null,
			workspaceSymbolProviders: () => []
		);

		Assert.IsFalse(without.Descriptors.Any(command => command.Id.EndsWith("Symbols", StringComparison.Ordinal)));

		Assert.AreSequenceEqual(
			["editor.searchWorkspaceSymbols"],
			[.. workspaceOnly.Descriptors.Select(command => command.Id).Where(id => id.EndsWith("Symbols", StringComparison.Ordinal))]
		);

		Assert.AreSequenceEqual(
			["editor.getDocumentSymbols", "editor.searchWorkspaceSymbols"],

			[
				.. both
					.Descriptors.Select(command => command.Id)
					.Where(id => id.EndsWith("Symbols", StringComparison.Ordinal))
					.Order(StringComparer.Ordinal),
			]
		);

		Assert.IsTrue(
			both.Descriptors.Where(command => command.Id.EndsWith("Symbols", StringComparison.Ordinal))
				.All(command => command.Kind == CommandKind.Query)
		);
	}

	[TestMethod]
	public void CreateCommands_ASymbolProviderWithoutAWayToReadText_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new EditorCommandTestHost(symbolProviderFor: _ => null));

	[TestMethod]
	public async Task GetDocumentSymbols_AnswersTheTreeWithPositionsAndPassesTheTextToTheProvider()
	{
		DocumentSymbol[] symbols =
		[
			Symbol(name: "a", kind: DocumentSymbolKind.Variable, offset: 0, length: 11),
			Symbol("greet", DocumentSymbolKind.Function, 12, 33, Symbol(name: "a", kind: DocumentSymbolKind.Variable, offset: 33, length: 8)),
		];

		var provider = new RecordingDocumentSymbolProvider(symbols);

		using var host = new EditorCommandTestHost(readText: (_, _) => Task.FromResult<string?>(Text), symbolProviderFor: _ => provider);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDocumentSymbols", new { path = s_path }));

		DocumentSymbolRequest request = Assert.ContainsSingle(provider.Requests);

		Assert.AreEqual(Text, request.DocumentText);
		Assert.AreEqual(s_document, request.DocumentUri);
		Assert.AreEqual(s_path, answer.GetProperty("path").GetString());
		Assert.AreEqual(3, answer.GetProperty("total").GetInt32());
		Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());

		JsonElement greet = answer.GetProperty("symbols")[1];

		Assert.AreEqual("greet", greet.GetProperty("name").GetString());
		Assert.AreEqual("function", greet.GetProperty("kind").GetString(), ignoreCase: true);
		Assert.AreEqual(1, greet.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(0, greet.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
		Assert.AreEqual(1, greet.GetProperty("selectionRange").GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual("a", greet.GetProperty("children")[0].GetProperty("name").GetString());
		Assert.AreEqual(2, greet.GetProperty("children")[0].GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
	}

	[TestMethod]
	public async Task GetDocumentSymbols_NarrowsTheAnswerOfTheProviderWithTheFilter_AndKeepsTheAncestorOfAMatch()
	{
		DocumentSymbol[] symbols =
		[
			Symbol("greet", DocumentSymbolKind.Function, 12, 33, Symbol(name: "loud", kind: DocumentSymbolKind.Variable, offset: 33, length: 8)),
			Symbol("holder", DocumentSymbolKind.Class, 50, 20, Symbol(name: "greeting", kind: DocumentSymbolKind.Variable, offset: 55, length: 8)),
			Symbol(name: "zeta", kind: DocumentSymbolKind.Variable, offset: 80, length: 4),
		];

		var provider = new RecordingDocumentSymbolProvider(symbols);

		using var host = new EditorCommandTestHost(readText: (_, _) => Task.FromResult<string?>(Text), symbolProviderFor: _ => provider);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDocumentSymbols", new { path = s_path, filter = "GRE" }));

		// The filter narrows what the provider answered: the match keeps its place, the child that does not match goes, and the symbol
		// that only holds a match stays as its ancestor.
		Assert.AreEqual(3, answer.GetProperty("total").GetInt32());
		Assert.AreEqual(2, answer.GetProperty("symbols").GetArrayLength());
		Assert.AreEqual("greet", answer.GetProperty("symbols")[0].GetProperty("name").GetString());
		Assert.AreEqual(0, answer.GetProperty("symbols")[0].GetProperty("children").GetArrayLength());
		Assert.AreEqual("holder", answer.GetProperty("symbols")[1].GetProperty("name").GetString());
		Assert.AreEqual("greeting", answer.GetProperty("symbols")[1].GetProperty("children")[0].GetProperty("name").GetString());
	}

	[TestMethod]
	public async Task GetDocumentSymbols_AProviderWithNoAnswer_ListsNoSymbols()
	{
		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>(Text),
			symbolProviderFor: _ => new RecordingDocumentSymbolProvider(symbols: null)
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDocumentSymbols", new { path = s_path }));

		Assert.AreEqual(0, answer.GetProperty("total").GetInt32());
		Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());
		Assert.AreEqual(0, answer.GetProperty("symbols").GetArrayLength());
	}

	[TestMethod]
	public async Task GetDocumentSymbols_CutsToMaxCountFromTheTopDownAndTotalStaysTheFullCount()
	{
		DocumentSymbol[] symbols =
		[
			Symbol("first", DocumentSymbolKind.Class, 0, 11, Symbol(name: "inner", kind: DocumentSymbolKind.Method, offset: 0, length: 5)),
			Symbol(name: "second", kind: DocumentSymbolKind.Class, offset: 12, length: 20),
		];

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>(Text),
			symbolProviderFor: _ => new RecordingDocumentSymbolProvider(symbols)
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDocumentSymbols", new { path = s_path, maxCount = 2 }));

		Assert.AreEqual(3, answer.GetProperty("total").GetInt32());
		Assert.IsTrue(answer.GetProperty("truncated").GetBoolean());
		Assert.AreEqual(1, answer.GetProperty("symbols").GetArrayLength());
		Assert.AreEqual("inner", answer.GetProperty("symbols")[0].GetProperty("children")[0].GetProperty("name").GetString());
	}

	[TestMethod]
	public async Task GetDocumentSymbols_AnswersTheIdentifierOfEachKind_AndAnAnswerReadsACustomKindBack()
	{
		var chapter = DocumentSymbolKind.CreateCustom("vendor.Chapter");

		DocumentSymbol[] symbols =
		[
			Symbol(name: "first", kind: DocumentSymbolKind.Function, offset: 0, length: 5),
			Symbol(name: "second", kind: chapter, offset: 6, length: 5),
			Symbol(name: "third", kind: DocumentSymbolKind.Section, offset: 12, length: 5),
		];

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>(Text),
			symbolProviderFor: _ => new RecordingDocumentSymbolProvider(symbols)
		);

		CommandRunResult result = await host.RunAsync("editor.getDocumentSymbols", new { path = s_path });
		JsonElement answer = EditorCommandTestHost.ValueOf(result);

		Assert.AreSequenceEqual(
			["Function", "vendor.Chapter", "Section"],
			[.. answer.GetProperty("symbols").EnumerateArray().Select(symbol => symbol.GetProperty("kind").GetString())]
		);

		DocumentSymbolsReading? reading = result.ReadValue<DocumentSymbolsReading>();

		Assert.IsNotNull(reading);
		Assert.AreSame(DocumentSymbolKind.Function, reading.Symbols[0].Kind);
		Assert.AreEqual(chapter, reading.Symbols[1].Kind);
		Assert.AreSame(DocumentSymbolKind.Section, reading.Symbols[2].Kind);
	}

	[TestMethod]
	public void ResultSchemas_DescribeTheKindOfASymbolAsAString()
	{
		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>(Text),
			symbolProviderFor: _ => null,
			workspaceSymbolProviders: () => []
		);

		CommandDescriptor documentSymbols = host.Descriptors.Single(command => command.Id == "editor.getDocumentSymbols");
		CommandDescriptor workspaceSymbols = host.Descriptors.Single(command => command.Id == "editor.searchWorkspaceSymbols");

		foreach (CommandDescriptor command in new[] { documentSymbols, workspaceSymbols })
		{
			JsonElement kind = command
				.ResultSchema!.Value.GetProperty("properties")
				.GetProperty("symbols")
				.GetProperty("items")
				.GetProperty("properties")
				.GetProperty("kind");

			Assert.Contains("as a string", kind.GetProperty("description").GetString()!, command.Id);
		}
	}

	[TestMethod]
	public async Task GetDocumentSymbols_ARangePastTheEndOfTheText_IsClampedInsteadOfFailing()
	{
		DocumentSymbol[] symbols =
		[
			new(name: "late", kind: DocumentSymbolKind.Variable, range: new TextRange(Text.Length - 2, 500), selectionRange: null),
		];

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>(Text),
			symbolProviderFor: _ => new RecordingDocumentSymbolProvider(symbols)
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDocumentSymbols", new { path = s_path }));
		JsonElement range = answer.GetProperty("symbols")[0].GetProperty("range");

		Assert.AreEqual(4, range.GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual(0, range.GetProperty("end").GetProperty("character").GetInt32());
		Assert.AreEqual(JsonValueKind.Null, answer.GetProperty("symbols")[0].GetProperty("selectionRange").ValueKind);
	}

	[TestMethod]
	public async Task GetDocumentSymbols_WithNoProviderForTheDocument_IsUnavailable()
	{
		using var host = new EditorCommandTestHost(readText: (_, _) => Task.FromResult<string?>(Text), symbolProviderFor: _ => null);

		CommandRunResult result = await host.RunAsync("editor.getDocumentSymbols", new { path = s_path });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("No provider", result.Message!);
	}

	[TestMethod]
	public async Task GetDocumentSymbols_ADocumentTheHostCannotRead_IsUnavailable()
	{
		var provider = new RecordingDocumentSymbolProvider([]);

		using var host = new EditorCommandTestHost(readText: (_, _) => Task.FromResult<string?>(null), symbolProviderFor: _ => provider);

		CommandRunResult result = await host.RunAsync("editor.getDocumentSymbols", new { path = s_path });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("cannot be read", result.Message!);
		Assert.IsEmpty(provider.Requests);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_AnswersTheIdentifierOfAKind_AndAnAnswerReadsACustomKindBack()
	{
		var chapter = DocumentSymbolKind.CreateCustom("vendor.Chapter");

		var provider = new FakeWorkspaceSymbolProvider([
			new WorkspaceSymbol("greet", chapter, new WorkspaceSymbolLocation(s_document, Range(1, 9, 14))),
			Located("greeting", s_other, Range(2, 0, 3)),
		]);

		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [provider]);

		CommandRunResult result = await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" });
		JsonElement answer = EditorCommandTestHost.ValueOf(result);

		Assert.AreSequenceEqual(
			["vendor.Chapter", "Function"],
			[.. answer.GetProperty("symbols").EnumerateArray().Select(symbol => symbol.GetProperty("kind").GetString())]
		);

		WorkspaceSymbolsReading? reading = result.ReadValue<WorkspaceSymbolsReading>();

		Assert.IsNotNull(reading);
		Assert.AreEqual(chapter, reading.Symbols[0].Kind);
		Assert.AreSame(DocumentSymbolKind.Function, reading.Symbols[1].Kind);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_MergesTheProvidersAndResolvesTheRangeOfASymbolThatHasNone()
	{
		var first = new FakeWorkspaceSymbolProvider([Located("greet", s_document, Range(1, 9, 14))]) { ResolvedRange = Range(0, 0, 1) };
		var second = new FakeWorkspaceSymbolProvider([Located("greeting", s_other)]) { ResolvedRange = Range(7, 2, 10) };

		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [first, second]);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" }));

		Assert.AreEqual("gre", answer.GetProperty("query").GetString());
		Assert.AreEqual(2, answer.GetProperty("total").GetInt32());
		Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());
		Assert.AreSequenceEqual(["gre"], first.Queries);
		Assert.AreSequenceEqual(["gre"], second.Queries);
		Assert.AreEqual(0, first.ResolveCount);
		Assert.AreEqual(1, second.ResolveCount);

		JsonElement symbols = answer.GetProperty("symbols");

		Assert.AreSequenceEqual(["greet", "greeting"], [.. symbols.EnumerateArray().Select(symbol => symbol.GetProperty("name").GetString())]);
		Assert.AreEqual(s_path, symbols[0].GetProperty("path").GetString());
		Assert.AreEqual("function", symbols[0].GetProperty("kind").GetString(), ignoreCase: true);
		Assert.AreEqual(1, symbols[0].GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(7, symbols[1].GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_CutsToMaxCountAndResolvesOnlyTheSymbolsItAnswers()
	{
		var provider = new FakeWorkspaceSymbolProvider([Located("a", s_document), Located("b", s_document), Located("c", s_document)])
		{
			ResolvedRange = Range(0, 0, 1),
		};

		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [provider]);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "x", maxCount = 2 }));

		Assert.AreEqual(3, answer.GetProperty("total").GetInt32());
		Assert.IsTrue(answer.GetProperty("truncated").GetBoolean());
		Assert.AreEqual(2, answer.GetProperty("symbols").GetArrayLength());
		Assert.AreEqual(2, provider.ResolveCount);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_ASymbolOutsideTheWorkspaceFolders_IsLeftOut()
	{
		DocumentUri outside = TestDocumentUris.Of(Path.Combine(TestPaths.SecondaryRoot, "lib.lua"));
		var provider = new FakeWorkspaceSymbolProvider([Located("inside", s_document, Range(0, 0, 1)), Located("outside", outside, Range(0, 0, 1))]);

		using var host = new EditorCommandTestHost(
			new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] },
			workspaceSymbolProviders: () => [provider]
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "x" }));

		Assert.AreEqual(1, answer.GetProperty("total").GetInt32());
		Assert.AreEqual("inside", answer.GetProperty("symbols")[0].GetProperty("name").GetString());
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_AServerThatIsLoading_IsWaitedForOnceAndAskedAgain()
	{
		var provider = new FakeWorkspaceSymbolProvider([Located("greet", s_document, Range(1, 9, 14))]);

		provider.StartLoading();

		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [provider]);

		Task<CommandRunResult> search = host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" });

		await TestPolling.UntilAsync(() => provider.Queries.Count == 1, TestPolling.DefaultTimeout);
		Assert.IsFalse(search.IsCompleted);

		provider.FinishLoading();

		JsonElement answer = EditorCommandTestHost.ValueOf(await search);

		Assert.AreEqual(1, answer.GetProperty("total").GetInt32());
		Assert.AreSequenceEqual(["gre", "gre"], provider.Queries);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_AServerThatLoadsLongerThanTheWait_AnswersWhatItFound()
	{
		var provider = new FakeWorkspaceSymbolProvider([Located("greet", s_document, Range(1, 9, 14))]);

		provider.StartLoading();

		using var host = new EditorCommandTestHost(
			new EditorCommandOptions { WorkspaceSymbolLoadTimeout = TimeSpan.FromMilliseconds(30) },
			workspaceSymbolProviders: () => [provider]
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" }));

		Assert.AreEqual(0, answer.GetProperty("total").GetInt32());
		Assert.AreEqual(0, answer.GetProperty("symbols").GetArrayLength());
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_WithAZeroWait_AsksOnceEvenWhenAServerIsLoading()
	{
		var provider = new FakeWorkspaceSymbolProvider([]);

		provider.StartLoading();

		using var host = new EditorCommandTestHost(
			new EditorCommandOptions { WorkspaceSymbolLoadTimeout = TimeSpan.Zero },
			workspaceSymbolProviders: () => [provider]
		);

		EditorCommandTestHost.ValueOf(await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" }));

		Assert.AreEqual(1, provider.Queries.Count);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_WithNoProviderRunning_IsUnavailable()
	{
		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => []);

		CommandRunResult result = await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("language server", result.Message!);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_AProviderThatFailsBesideOneThatAnswers_AnswersTheSymbolsOfTheOther()
	{
		var working = new FakeWorkspaceSymbolProvider([Located("greet", s_document, Range(0, 0, 1))]);

		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [new ThrowingWorkspaceSymbolProvider("boom"), working]);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" }));

		Assert.AreEqual(1, answer.GetProperty("total").GetInt32());
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_EveryProviderFailing_IsUnavailableWithTheCause()
	{
		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [new ThrowingWorkspaceSymbolProvider("server crashed")]);

		CommandRunResult result = await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "gre" });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("server crashed", result.Message!);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_ABlankQueryOrANegativeCount_IsRefusedBeforeAnyProviderIsAsked()
	{
		var provider = new FakeWorkspaceSymbolProvider([]);

		using var host = new EditorCommandTestHost(workspaceSymbolProviders: () => [provider]);

		CommandRunResult blank = await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "  " });
		CommandRunResult negative = await host.RunAsync("editor.searchWorkspaceSymbols", new { query = "x", maxCount = -1 });

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, blank.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, negative.Outcome);
		Assert.IsEmpty(provider.Queries);
	}
}
