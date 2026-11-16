using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how each result that carries lines or positions reaches the host when the server ends
/// a line at more characters than the host does: the provider answers in the host's line numbering for every document
/// whose text it holds.
/// </summary>
[TestClass]
public sealed class ServerLineTerminatorResultScenarioTests
{
	// The server ends the first line at the line separator, so it counts one line more than the host does for the rest of the text.
	// Server lines: "-- note", "still the comment", "local value = 1", "return value", "". Host lines: the first two are one.
	private static readonly string s_requestedText = "-- note" + (char)0x2028 + "still the comment\nlocal value = 1\nreturn value\n";

	// Server lines: "-- other", "second", "function target() end", "". The first two are one host line.
	private static readonly string s_otherText = "-- other" + (char)0x2029 + "second\nfunction target() end\n";

	private static readonly string s_requestedPath = TestPaths.Script("requested.test");
	private static readonly string s_otherPath = TestPaths.Script("other.test");
	private static readonly string s_untrackedPath = TestPaths.Script("untracked.test");

	private static readonly DocumentUri s_requestedUri = TestDocumentUris.Of(s_requestedPath);
	private static readonly DocumentUri s_otherUri = TestDocumentUris.Of(s_otherPath);

	// `value` of the requested document, as the server numbers it and as the host does.
	private static readonly TextPositionRange s_valueOnTheServer = new(new TextPosition(2, 6), new TextPosition(2, 11));
	private static readonly TextPositionRange s_valueOnTheHost = new(new TextPosition(1, 6), new TextPosition(1, 11));

	// `target` of the other document, as the server numbers it and as the host does.
	private static readonly TextPositionRange s_targetOnTheServer = new(new TextPosition(2, 9), new TextPosition(2, 15));
	private static readonly TextPositionRange s_targetOnTheHost = new(new TextPosition(1, 9), new TextPosition(1, 15));

	private static async Task<LanguageServerFeatureProvider> CreateProviderAsync(FakeStatefulLanguageServerClient client)
	{
		LanguageServerProfile profile = TestProviders.Profile with { ServerLineTerminators = LineTerminatorMode.Unicode };

		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, profile: profile);

		// A host holds the documents it shows open, which is how the provider comes to hold their text. An open runs in the background, and a
		// location in a document whose text the provider does not hold yet keeps the server's numbering, so the provider holds both texts first.
		provider.OpenDocument(s_requestedUri, s_requestedText);
		provider.OpenDocument(s_otherUri, s_otherText);

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		return provider;
	}

	private static object RangeOf(TextPositionRange range)
	{
		return new
		{
			start = new { line = range.Start.Line, character = range.Start.Character },
			end = new { line = range.End.Line, character = range.End.Character },
		};
	}

	private static object LocationOf(DocumentUri uri, TextPositionRange range) => new { uri = uri.ToString(), range = RangeOf(range) };

	private static object ItemOf(string name, DocumentUri uri, TextPositionRange range, TextPositionRange selectionRange)
	{
		return new
		{
			name,
			kind = 12,
			uri = uri.ToString(),
			range = RangeOf(range),
			selectionRange = RangeOf(selectionRange),
			data = new { id = 1 },
		};
	}

	private static Func<JsonElement, CancellationToken, Task<JsonElement>> Answer(object result)
	{
		JsonElement element = JsonSerializer.SerializeToElement(result);
		return (_, _) => Task.FromResult(element);
	}

	private static int ValueOffset => s_requestedText.IndexOf("value", StringComparison.Ordinal);

	[TestMethod]
	public async Task GetFoldingRangesAsync_ReturnsTheLinesOfTheHost()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			FoldingRangeResponse = JsonSerializer.SerializeToElement(
				new object[] { new { startLine = 2, endLine = 3 }, new { startLine = 0, endLine = 3 } }
			),
		};

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		IReadOnlyList<FoldingRange>? ranges = await provider
			.GetFoldingRangesAsync(new FoldingRangeRequest(s_requestedUri, s_requestedText), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsNotNull(ranges);

		// The server's third line is the host's second, and the server's fourth is the host's third.
		Assert.AreSequenceEqual([new FoldingRange(1, 2), new FoldingRange(0, 2)], [.. ranges]);
	}

	[TestMethod]
	public async Task GetDefinitionAsync_ForATargetInTheRequestedDocument_ReturnsTheRangesOfTheHost()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			DefinitionResponse = JsonSerializer.SerializeToElement(new { uri = s_requestedUri.ToString(), range = RangeOf(s_valueOnTheServer) }),
		};

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		DefinitionLocation? definition = await provider
			.GetDefinitionAsync(
				new DefinitionRequest(
					documentUri: s_requestedUri,
					documentText: s_requestedText,
					symbolName: string.Empty,
					symbolOffset: ValueOffset
				),

				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(definition);
		Assert.IsNull(definition.DocumentUri, "A definition in the requested document carries no URI.");
		Assert.AreEqual(s_valueOnTheHost, definition.TargetRange);
	}

	[TestMethod]
	public async Task GetDefinitionAsync_ForATargetInAnotherTrackedDocument_ReturnsTheRangesOfTheHost()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			DefinitionResponse = JsonSerializer.SerializeToElement(new { uri = s_otherUri.ToString(), range = RangeOf(s_targetOnTheServer) }),
		};

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		DefinitionLocation? definition = await provider
			.GetDefinitionAsync(
				new DefinitionRequest(
					documentUri: s_requestedUri,
					documentText: s_requestedText,
					symbolName: string.Empty,
					symbolOffset: ValueOffset
				),

				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(definition);
		Assert.AreEqual(s_otherUri.ToString(), definition.DocumentUri?.ToString());
		Assert.AreEqual(s_targetOnTheHost, definition.TargetRange);
	}

	[TestMethod]
	public async Task GetDefinitionAsync_ForATargetInADocumentTheProviderDoesNotHold_KeepsThePositionsOfTheServer()
	{
		DocumentUri untracked = TestDocumentUris.Of(s_untrackedPath);

		using var client = new FakeStatefulLanguageServerClient
		{
			DefinitionResponse = JsonSerializer.SerializeToElement(new { uri = untracked.ToString(), range = RangeOf(s_targetOnTheServer) }),
		};

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		DefinitionLocation? definition = await provider
			.GetDefinitionAsync(
				new DefinitionRequest(
					documentUri: s_requestedUri,
					documentText: s_requestedText,
					symbolName: string.Empty,
					symbolOffset: ValueOffset
				),

				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(definition);
		Assert.AreEqual(s_targetOnTheServer, definition.TargetRange, "Without the text of the document the positions cannot be converted.");
	}

	[TestMethod]
	public async Task GetTypeDefinitionAsync_ReturnsTheRangesOfTheHost()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsTypeDefinition = true };

		client.CustomRequestHandlers["textDocument/typeDefinition"] = Answer(new object[] { LocationOf(s_requestedUri, s_valueOnTheServer) });

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		DefinitionLocation? definition = await provider
			.GetTypeDefinitionAsync(
				new DefinitionRequest(
					documentUri: s_requestedUri,
					documentText: s_requestedText,
					symbolName: string.Empty,
					symbolOffset: ValueOffset
				),

				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(definition);
		Assert.AreEqual(s_valueOnTheHost, definition.TargetRange);
	}

	[TestMethod]
	public async Task GetReferencesAsync_ReturnsTheRangesOfTheHostInTheRequestedAndInAnotherTrackedDocument()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			ReferenceResponse = JsonSerializer.SerializeToElement(
				new object[] { LocationOf(s_requestedUri, s_valueOnTheServer), LocationOf(s_otherUri, s_targetOnTheServer) }
			),
		};

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		IReadOnlyList<ReferenceLocation> references = await provider
			.GetReferencesAsync(new ReferenceRequest(s_requestedUri, s_requestedText, ValueOffset), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.HasCount(2, references);
		Assert.AreEqual(s_valueOnTheHost, references[0].Range);
		Assert.AreEqual(s_targetOnTheHost, references[1].Range);
	}

	[TestMethod]
	public async Task PrepareCallHierarchyAsync_ReturnsTheRangesOfTheHost()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsCallHierarchy = true };

		client.CustomRequestHandlers["textDocument/prepareCallHierarchy"] = Answer(
			new object[]
			{
				ItemOf(
					name: "value",
					uri: s_requestedUri,
					range: new TextPositionRange(new TextPosition(2, 0), new TextPosition(2, 15)),
					selectionRange: s_valueOnTheServer
				),
			}
		);

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		IReadOnlyList<HierarchyItem> items = await provider
			.PrepareCallHierarchyAsync(new HierarchyRequest(s_requestedUri, s_requestedText, ValueOffset), TestContext.CancellationToken)
			.ConfigureAwait(false);

		HierarchyItem item = Assert.ContainsSingle(items);

		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 15)), item.Range);
		Assert.AreEqual(s_valueOnTheHost, item.SelectionRange);
	}

	[TestMethod]
	public async Task GetIncomingCallsAsync_ReturnsTheRangesOfTheHostInTheDocumentOfTheCaller()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsCallHierarchy = true };

		client.CustomRequestHandlers["textDocument/prepareCallHierarchy"] = Answer(
			new object[] { ItemOf(name: "value", uri: s_requestedUri, range: s_valueOnTheServer, selectionRange: s_valueOnTheServer) }
		);

		client.CustomRequestHandlers["callHierarchy/incomingCalls"] = Answer(
			new object[]
			{
				new
				{
					from = ItemOf(name: "caller", uri: s_otherUri, range: s_targetOnTheServer, selectionRange: s_targetOnTheServer),
					fromRanges = new[] { RangeOf(s_targetOnTheServer) },
				},
			}
		);

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		HierarchyItem item = Assert.ContainsSingle(
			await provider
				.PrepareCallHierarchyAsync(new HierarchyRequest(s_requestedUri, s_requestedText, ValueOffset), TestContext.CancellationToken)
				.ConfigureAwait(false)
		);

		IReadOnlyList<HierarchyCall>? calls = await provider.GetIncomingCallsAsync(item, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNotNull(calls);

		HierarchyCall call = Assert.ContainsSingle(calls);

		Assert.AreEqual(s_targetOnTheHost, call.Item.SelectionRange);
		Assert.AreEqual(s_targetOnTheHost, Assert.ContainsSingle(call.CallRanges));
	}

	[TestMethod]
	public async Task GetOutgoingCallsAsync_ReturnsTheRangesOfTheHostInTheDocumentOfTheQueriedItem()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsCallHierarchy = true };

		client.CustomRequestHandlers["textDocument/prepareCallHierarchy"] = Answer(
			new object[] { ItemOf(name: "value", uri: s_requestedUri, range: s_valueOnTheServer, selectionRange: s_valueOnTheServer) }
		);

		// The ranges of an outgoing call lie in the document of the queried item, and the callee lies in another one.
		client.CustomRequestHandlers["callHierarchy/outgoingCalls"] = Answer(
			new object[]
			{
				new
				{
					to = ItemOf(name: "callee", uri: s_otherUri, range: s_targetOnTheServer, selectionRange: s_targetOnTheServer),
					fromRanges = new[] { RangeOf(s_valueOnTheServer) },
				},
			}
		);

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		HierarchyItem item = Assert.ContainsSingle(
			await provider
				.PrepareCallHierarchyAsync(new HierarchyRequest(s_requestedUri, s_requestedText, ValueOffset), TestContext.CancellationToken)
				.ConfigureAwait(false)
		);

		IReadOnlyList<HierarchyCall>? calls = await provider.GetOutgoingCallsAsync(item, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNotNull(calls);

		HierarchyCall call = Assert.ContainsSingle(calls);

		Assert.AreEqual(s_targetOnTheHost, call.Item.SelectionRange);
		Assert.AreEqual(s_valueOnTheHost, Assert.ContainsSingle(call.CallRanges));
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_ReturnsTheRangeOfTheHostForASymbolInATrackedDocument()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			WorkspaceSymbolResponse = JsonSerializer.SerializeToElement(
				new object[]
				{
					new
					{
						name = "target",
						kind = 12,
						location = LocationOf(s_otherUri, s_targetOnTheServer),
					},
				}
			),
		};

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		IReadOnlyList<WorkspaceSymbol> symbols = await provider
			.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("tar"), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(s_targetOnTheHost, Assert.ContainsSingle(symbols).Location.Range);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_ReturnsTheRangeOfTheHost()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsPrepareRename = true };

		client.CustomRequestHandlers["textDocument/prepareRename"] = Answer(new { range = RangeOf(s_valueOnTheServer) });

		using LanguageServerFeatureProvider provider = await CreateProviderAsync(client).ConfigureAwait(false);

		RenamePreparationResult result = await provider
			.PrepareRenameAsync(new RenamePreparationRequest(s_requestedUri, s_requestedText, ValueOffset), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, result.Outcome);

		RenamePreparation? preparation = result.Preparation;

		Assert.IsNotNull(preparation);
		Assert.AreEqual(s_valueOnTheHost, preparation.Range);
		Assert.AreEqual("value", preparation.Placeholder);
	}

	public required TestContext TestContext { get; set; }
}
