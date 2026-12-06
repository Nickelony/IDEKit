using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentSymbolProviderTests
{
	private const string Document = "local alpha = 1\nlocal beta = 2";

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_SendsADocumentScopedRequest()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new DocumentSymbolProvider(pipeline, TestProviderContext.Create(client: null)).GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(TestPaths.Script("a.lua")), Document),
			CancellationToken.None
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.DocumentSymbol, request.Method);
		Assert.IsNull(request.Offset);
		Assert.AreEqual(default, request.Position);

		Assert.AreEqual(
			RecordingDocumentRequestPipeline.RecordedRequest.Uri,
			request.Parameters.GetProperty("textDocument").GetProperty("uri").GetString()
		);
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_GatesTheRequestOnTheDocumentSymbolCapability()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new DocumentSymbolProvider(pipeline, TestProviderContext.Create(client: null)).GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(TestPaths.Script("a.lua")), Document),
			CancellationToken.None
		);

		Func<ILanguageServerClient, bool>? gate = pipeline.SingleRequest.SupportsRequest;

		Assert.IsNotNull(gate);

		using var unsupported = new FakeLanguageServerClient { SupportsDocumentSymbols = false };
		using var supported = new FakeLanguageServerClient { SupportsDocumentSymbols = true };

		Assert.IsFalse(gate(unsupported));
		Assert.IsTrue(gate(supported));
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_WithoutAResponse_HasNoAnswer()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		IReadOnlyList<DocumentSymbol>? symbols = await new DocumentSymbolProvider(
			pipeline,
			TestProviderContext.Create(client: null)
		).GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(TestPaths.Script("a.lua")), Document),
			CancellationToken.None
		);

		Assert.IsNull(symbols);
		Assert.IsNull(pipeline.SingleRequest.FallbackValue);
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_ADocumentTheServerFoundNoSymbolsIn_ReturnsAnEmptyList()
	{
		var pipeline = new RecordingDocumentRequestPipeline { Response = TestPayloads.Deserialize<DocumentSymbolResponse>(Array.Empty<object>()) };

		IReadOnlyList<DocumentSymbol>? symbols = await new DocumentSymbolProvider(
			pipeline,
			TestProviderContext.Create(client: null)
		).GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(TestPaths.Script("a.lua")), Document),
			CancellationToken.None
		);

		Assert.IsNotNull(symbols);
		Assert.IsEmpty(symbols);
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_AnswersTheWholeOutlineOfTheServer()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<DocumentSymbolResponse>(
				new[]
				{
					new
					{
						name = "alpha",
						kind = 13,
						range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 15 } },
						selectionRange = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 11 } },
					},

					new
					{
						name = "beta",
						kind = 13,
						range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 14 } },
						selectionRange = new { start = new { line = 1, character = 6 }, end = new { line = 1, character = 10 } },
					},
				}
			),
		};

		IReadOnlyList<DocumentSymbol>? symbols = await new DocumentSymbolProvider(
			pipeline,
			TestProviderContext.Create(client: null)
		).GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(TestPaths.Script("a.lua")), Document),
			CancellationToken.None
		);

		// The request names no filter, so the provider answers every symbol and a host narrows them by name.
		Assert.IsNotNull(symbols);
		Assert.AreSequenceEqual(["alpha", "beta"], [.. symbols.Select(symbol => symbol.Name)]);
		Assert.AreEqual("alpha", Assert.ContainsSingle(DocumentSymbolFilter.FilterByName(symbols, "alp")).Name);
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_KeepsFlatEntriesOfTheRequestedDocumentOnly()
	{
		string filePath = TestPaths.Script("a.lua");

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<DocumentSymbolResponse>(
				new[]
				{
					new
					{
						name = "alpha",
						kind = 13,

						location = new
						{
							uri = FileUriConversion.FromPath(filePath),
							range = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 11 } },
						},
					},

					new
					{
						name = "foreign",
						kind = 13,

						location = new
						{
							uri = FileUriConversion.FromPath(TestPaths.Script("other.lua")),
							range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 5 } },
						},
					},
				}
			),
		};

		IReadOnlyList<DocumentSymbol>? symbols = await new DocumentSymbolProvider(
			pipeline,
			TestProviderContext.Create(client: null)
		).GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of(filePath), Document),
			CancellationToken.None
		);

		// The pipeline hands the normalized path of the requested document, which decides which flat entry belongs to it.
		Assert.IsNotNull(symbols);
		Assert.AreEqual("alpha", Assert.ContainsSingle(symbols).Name);
	}
}
