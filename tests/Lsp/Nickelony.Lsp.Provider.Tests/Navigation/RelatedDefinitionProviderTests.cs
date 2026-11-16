using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the type definition, declaration and implementation requests are sent, gated and read back.
/// </summary>
[TestClass]
public sealed class RelatedDefinitionProviderTests
{
	private const string Document = "local a = 1\nprint(a)";

	private static readonly string s_path = TestPaths.Script("a.lua");

	private static DefinitionRequest Request(int? symbolOffset = 18) =>
		new(documentUri: TestDocumentUris.Of(s_path), documentText: Document, symbolName: "a", symbolOffset: symbolOffset);

	private static RelatedDefinitionProvider CreateProvider(RecordingDocumentRequestPipeline pipeline) =>
		new(pipeline, TestProviderContext.Create(client: null));

	private static object Location(string path, int line) =>
		new { uri = new Uri(path).AbsoluteUri, range = new { start = new { line, character = 0 }, end = new { line, character = 1 } } };

	[TestMethod]
	public async Task GetTypeDefinitionAsync_SendsATypeDefinitionRequestAtTheCaretGatedOnTheFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await CreateProvider(pipeline).GetTypeDefinitionAsync(Request());

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.TypeDefinition, request.Method);
		Assert.AreEqual(new TextPosition(1, 6), request.Position);

		AssertGate(
			request,
			new FakeLanguageServerClient { SupportsTypeDefinition = true },
			new FakeLanguageServerClient { SupportsDeclaration = true }
		);
	}

	[TestMethod]
	public async Task GetDeclarationAsync_SendsADeclarationRequestAtTheCaretGatedOnTheFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await CreateProvider(pipeline).GetDeclarationAsync(Request());

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.Declaration, request.Method);
		Assert.AreEqual(new TextPosition(1, 6), request.Position);

		AssertGate(
			request,
			new FakeLanguageServerClient { SupportsDeclaration = true },
			new FakeLanguageServerClient { SupportsImplementation = true }
		);
	}

	[TestMethod]
	public async Task GetImplementationsAsync_SendsAnImplementationRequestAtTheCaretGatedOnTheFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await CreateProvider(pipeline).GetImplementationsAsync(Request());

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.Implementation, request.Method);
		Assert.AreEqual(new TextPosition(1, 6), request.Position);

		AssertGate(
			request,
			new FakeLanguageServerClient { SupportsImplementation = true },
			new FakeLanguageServerClient { SupportsTypeDefinition = true }
		);
	}

	[TestMethod]
	public async Task EveryRequest_WithoutASymbolOffset_SendsNothingAndAnswersTheFallback()
	{
		var pipeline = new RecordingDocumentRequestPipeline();
		RelatedDefinitionProvider provider = CreateProvider(pipeline);

		Assert.IsNull(await provider.GetTypeDefinitionAsync(Request(symbolOffset: null)));
		Assert.IsNull(await provider.GetDeclarationAsync(Request(symbolOffset: null)));
		Assert.IsEmpty(await provider.GetImplementationsAsync(Request(symbolOffset: null)));
		Assert.IsEmpty(pipeline.Requests);
	}

	[TestMethod]
	public async Task EveryRequest_WithoutAResponse_AnswersTheFallback()
	{
		RelatedDefinitionProvider provider = CreateProvider(new RecordingDocumentRequestPipeline());

		Assert.IsNull(await provider.GetTypeDefinitionAsync(Request()));
		Assert.IsNull(await provider.GetDeclarationAsync(Request()));
		Assert.IsEmpty(await provider.GetImplementationsAsync(Request()));
	}

	[TestMethod]
	public async Task GetTypeDefinitionAsync_ALocationInAnotherDocument_NamesThatDocument()
	{
		string otherPath = TestPaths.Script("types.lua");

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = PayloadTestHelpers.DeserializeDefinitionResponse(Location(otherPath, line: 3)),
		};

		DefinitionLocation? location = await CreateProvider(pipeline).GetTypeDefinitionAsync(Request());

		Assert.AreEqual(TestDocumentUris.Of(otherPath).ToString(), location?.DocumentUri?.ToString());
		Assert.AreEqual(new TextPosition(3, 0), location?.NavigationStart);
	}

	[TestMethod]
	public async Task GetDeclarationAsync_ALocationInTheRequestedDocument_NamesNoDocument()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = PayloadTestHelpers.DeserializeDefinitionResponse(Location(s_path, line: 0)),
		};

		DefinitionLocation? location = await CreateProvider(pipeline).GetDeclarationAsync(Request());

		Assert.IsNotNull(location);
		Assert.IsNull(location.DocumentUri);
	}

	[TestMethod]
	public async Task GetImplementationsAsync_AnswersEveryUsableLocationInServerOrder()
	{
		string otherPath = TestPaths.Script("b.lua");

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = PayloadTestHelpers.DeserializeDefinitionResponse(
				new object[]
				{
					Location(otherPath, line: 2),

					new
					{
						uri = "file://other-machine/share/c.lua",
						range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } },
					},

					Location(s_path, line: 0),
				}
			),
		};

		IReadOnlyList<DefinitionLocation> locations = await CreateProvider(pipeline).GetImplementationsAsync(Request());

		Assert.HasCount(2, locations);
		Assert.AreEqual(TestDocumentUris.Of(otherPath).ToString(), locations[0].DocumentUri?.ToString());
		Assert.IsNull(locations[1].DocumentUri);
	}

	private static void AssertGate(
		RecordingDocumentRequestPipeline.RecordedRequest request,
		FakeLanguageServerClient advertising,
		FakeLanguageServerClient other
	)
	{
		using (advertising)
		using (other)
		{
			Assert.IsNotNull(request.SupportsRequest);
			Assert.IsTrue(request.SupportsRequest(advertising));
			Assert.IsFalse(request.SupportsRequest(other));
		}
	}
}
