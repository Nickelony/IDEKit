using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class RenameProviderTests
{
	private const string Document = "local a = 1\nprint(a)";

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public async Task GetRenameEditsAsync_WithABlankNewName_SendsNothingAndReturnsNull(string newName)
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		WorkspaceEdit? edit = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(TestPaths.Script("a.lua")), documentText: Document, symbolOffset: 18, newName),
			CancellationToken.None
		);

		Assert.IsNull(edit);
		Assert.IsEmpty(pipeline.Requests);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_SendsTheNewNameAtTheSymbolPosition()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TestPaths.Script("a.lua")),
				documentText: Document,
				symbolOffset: 18,
				newName: "renamed"
			),

			CancellationToken.None
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.Rename, request.Method);
		Assert.AreEqual(new TextPosition(1, 6), request.Position);
		Assert.AreEqual("renamed", request.Parameters.GetProperty("newName").GetString());
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_GatesTheRequestOnTheRenameCapability()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TestPaths.Script("a.lua")),
				documentText: Document,
				symbolOffset: 0,
				newName: "renamed"
			),

			CancellationToken.None
		);

		Func<ILanguageServerClient, bool>? gate = pipeline.SingleRequest.SupportsRequest;

		Assert.IsNotNull(gate);

		using var unsupported = new FakeLanguageServerClient { SupportsRename = false };
		using var supported = new FakeLanguageServerClient { SupportsRename = true };

		Assert.IsFalse(gate(unsupported));
		Assert.IsTrue(gate(supported));
	}

	private static RenamePreparationRequest PreparationRequest(int symbolOffset = 18) =>
		new(documentUri: TestDocumentUris.Of(TestPaths.Script("a.lua")), documentText: Document, symbolOffset);

	[TestMethod]
	public async Task PrepareRenameAsync_SendsThePrepareRenameRequestAtTheSymbolPosition()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(PreparationRequest(), CancellationToken.None);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.PrepareRename, request.Method);
		Assert.AreEqual(new TextPosition(1, 6), request.Position);
		Assert.IsFalse(request.Parameters.TryGetProperty("newName", out _));
		Assert.AreEqual(1, request.Parameters.GetProperty("position").GetProperty("line").GetInt32());
		Assert.AreEqual(RenamePreparationResult.Failed(), request.FallbackValue);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_GatesTheRequestOnThePrepareRenameCapability_AndAnswersTheIdentifierWhereRenameIsSupported()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(PreparationRequest(), CancellationToken.None);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.IsNotNull(request.SupportsRequest);
		Assert.IsNotNull(request.GetUnsupportedValue);

		using var prepares = new FakeLanguageServerClient { SupportsRename = true, SupportsPrepareRename = true };
		using var renamesOnly = new FakeLanguageServerClient { SupportsRename = true, SupportsPrepareRename = false };
		using var neither = new FakeLanguageServerClient { SupportsRename = false, SupportsPrepareRename = false };

		Assert.IsTrue(request.SupportsRequest(prepares));
		Assert.IsFalse(request.SupportsRequest(renamesOnly));

		// The server cannot vet the position, so the provider offers the identifier, as the specification's default behavior does.
		var word = (RenamePreparationResult)request.GetUnsupportedValue(renamesOnly)!;

		Assert.AreEqual(RenamePreparationOutcome.Renameable, word.Outcome);
		Assert.AreEqual("a", word.Preparation?.Placeholder);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 6), new TextPosition(1, 7)), word.Preparation?.Range);

		Assert.AreEqual(RenamePreparationResult.Unsupported(), request.GetUnsupportedValue(neither));
	}

	[TestMethod]
	public async Task PrepareRenameAsync_AServerRangeWithAPlaceholder_CarriesBoth()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = new PrepareRenameResponse
			{
				Range = new RangePayload(new PositionPayload(1, 6), new PositionPayload(1, 7)),
				Placeholder = "variable a",
			},
		};

		RenamePreparationResult result = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(
			PreparationRequest(),
			CancellationToken.None
		);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, result.Outcome);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 6), new TextPosition(1, 7)), result.Preparation?.Range);
		Assert.AreEqual("variable a", result.Preparation?.Placeholder);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_AServerRangeWithoutAPlaceholder_UsesTheTextOfTheRange()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = new PrepareRenameResponse { Range = new RangePayload(new PositionPayload(0, 6), new PositionPayload(0, 7)) },
		};

		RenamePreparationResult result = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(
			PreparationRequest(symbolOffset: 6),
			CancellationToken.None
		);

		Assert.AreEqual("a", result.Preparation?.Placeholder);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_TheDefaultBehaviorAnswer_UsesTheIdentifierAtTheOffset()
	{
		var pipeline = new RecordingDocumentRequestPipeline { Response = new PrepareRenameResponse { DefaultBehavior = true } };

		RenamePreparationResult result = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(
			PreparationRequest(),
			CancellationToken.None
		);

		Assert.AreEqual("a", result.Preparation?.Placeholder);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_AnAnswerWithoutAUsableRange_IsNotRenameable()
	{
		var pipeline = new RecordingDocumentRequestPipeline { Response = new PrepareRenameResponse() };

		RenamePreparationResult result = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(
			PreparationRequest(),
			CancellationToken.None
		);

		Assert.AreEqual(RenamePreparationResult.NotRenameable(), result);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_WithoutAResponse_IsFailed()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		RenamePreparationResult result = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).PrepareRenameAsync(
			PreparationRequest(),
			CancellationToken.None
		);

		Assert.AreEqual(RenamePreparationResult.Failed(), result);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WhenTheRequestNamesTheDocumentThroughAnUnnormalizedPath_CarriesTheRequestsIdentifier()
	{
		string path = TestPaths.Script("a.lua");
		string unnormalizedPath = Path.Combine(TestPaths.Root, "Scripts", "..", "Scripts", "a.lua");

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<WorkspaceEditPayload>(
				new
				{
					changes = new Dictionary<string, object[]>
					{
						[new Uri(path).AbsoluteUri] =
						[
							new
							{
								range = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 7 } },
								newText = "renamed",
							},
						],
					},
				}
			),
		};

		WorkspaceEdit? edit = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(unnormalizedPath), documentText: Document, symbolOffset: 6, newName: "renamed"),
			CancellationToken.None
		);

		// The pipeline hands the normalized path of the request, so the edit of the requested document carries the identifier the host used.
		Assert.IsNotNull(edit);
		Assert.AreEqual(TestDocumentUris.Of(unnormalizedPath).ToString(), Assert.ContainsSingle(edit.DocumentEdits).DocumentUri.ToString());
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WhenTheRequestNamesTheDocumentThroughAnUnnormalizedPath_KeepsTheHostVersionOfTheEdit()
	{
		string path = TestPaths.Script("a.lua");
		string unnormalizedPath = Path.Combine(TestPaths.Root, "Scripts", "..", "Scripts", "a.lua");

		ProviderContext context = TestProviderContext.Create(client: null);
		context.Documents.Synchronize(filePath: path, content: Document, leases: DocumentLeaseKinds.Open, hostVersion: 12);

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<WorkspaceEditPayload>(
				new
				{
					documentChanges = new[]
					{
						new
						{
							textDocument = new { uri = new Uri(path).AbsoluteUri, version = 1 },

							edits = new[]
							{
								new
								{
									range = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 7 } },
									newText = "renamed",
								},
							},
						},
					},
				}
			),
		};

		WorkspaceEdit? edit = await new RenameProvider(pipeline, context).GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(unnormalizedPath), documentText: Document, symbolOffset: 6, newName: "renamed"),
			CancellationToken.None
		);

		TextDocumentEdit documentEdit = Assert.ContainsSingle(edit?.DocumentEdits ?? []);

		Assert.AreEqual(TestDocumentUris.Of(unnormalizedPath).ToString(), documentEdit.DocumentUri.ToString());
		Assert.AreEqual(12L, documentEdit.Version);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WithoutAResponse_ReturnsNull()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		WorkspaceEdit? edit = await new RenameProvider(pipeline, TestProviderContext.Create(client: null)).GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(TestPaths.Script("a.lua")),
				documentText: Document,
				symbolOffset: 0,
				newName: "renamed"
			),

			CancellationToken.None
		);

		Assert.IsNull(edit);
	}
}
