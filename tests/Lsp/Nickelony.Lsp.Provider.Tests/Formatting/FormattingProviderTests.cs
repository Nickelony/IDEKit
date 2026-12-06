using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class FormattingProviderTests
{
	private const string Document = "local a=1";

	[TestMethod]
	[DataRow(2, true)]
	[DataRow(3, false)]
	[DataRow(8, false)]
	public async Task GetFormattingEditsAsync_SendsTheFormattingOptions(int tabSize, bool insertSpaces)
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(
				TestDocumentUris.Of(TestPaths.Script("a.lua")),
				Document,
				new FormattingOptions { TabSize = tabSize, InsertSpaces = insertSpaces }
			),

			CancellationToken.None
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.Formatting, request.Method);
		Assert.AreEqual(tabSize, request.Parameters.GetProperty("options").GetProperty("tabSize").GetInt32());
		Assert.AreEqual(insertSpaces, request.Parameters.GetProperty("options").GetProperty("insertSpaces").GetBoolean());
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_SendsTheWhitespaceOptionsThatAreSet_AndOmitsTheOthers()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(
				TestDocumentUris.Of(TestPaths.Script("a.lua")),
				Document,
				new FormattingOptions { TrimTrailingWhitespace = true, InsertFinalNewline = false }
			),

			CancellationToken.None
		);

		JsonElement options = pipeline.SingleRequest.Parameters.GetProperty("options");

		Assert.IsTrue(options.GetProperty("trimTrailingWhitespace").GetBoolean());
		Assert.IsFalse(options.GetProperty("insertFinalNewline").GetBoolean());
		Assert.IsFalse(options.TryGetProperty("trimFinalNewlines", out _));
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public async Task GetFormattingEditsAsync_NonPositiveTabSize_SendsTheDefaultTabSize(int tabSize)
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(
				TestDocumentUris.Of(TestPaths.Script("a.lua")),
				Document,
				new FormattingOptions { TabSize = tabSize, InsertSpaces = true }
			),

			CancellationToken.None
		);

		JsonElement options = pipeline.SingleRequest.Parameters.GetProperty("options");

		Assert.AreEqual(FormattingOptions.DefaultTabSize, options.GetProperty("tabSize").GetInt32());
		Assert.IsTrue(options.GetProperty("insertSpaces").GetBoolean());
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_GatesTheRequestOnTheFormattingCapability()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(
				TestDocumentUris.Of(TestPaths.Script("a.lua")),
				Document,
				new FormattingOptions { TabSize = 4, InsertSpaces = true }
			),

			CancellationToken.None
		);

		Func<ILanguageServerClient, bool>? gate = pipeline.SingleRequest.SupportsRequest;

		Assert.IsNotNull(gate);

		using var unsupported = new FakeLanguageServerClient { SupportsFormatting = false };
		using var supported = new FakeLanguageServerClient { SupportsFormatting = true };

		Assert.IsFalse(gate(unsupported));
		Assert.IsTrue(gate(supported));
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_WithNoEdits_ReturnsAnEmptyList_BecauseTheDocumentNeedsNoChange()
	{
		var pipeline = new RecordingDocumentRequestPipeline { Response = Array.Empty<TextEditPayload>() };

		IReadOnlyList<TextEdit>? edits = await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(
				TestDocumentUris.Of(TestPaths.Script("a.lua")),
				Document,
				new FormattingOptions { TabSize = 4, InsertSpaces = true }
			),

			CancellationToken.None
		);

		Assert.IsNotNull(edits);
		Assert.IsEmpty(edits);
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_WithoutAResponse_ReturnsNull()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		IReadOnlyList<TextEdit>? edits = await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(TestDocumentUris.Of(TestPaths.Script("a.lua")), Document, new FormattingOptions { TabSize = 4, InsertSpaces = true }),
			CancellationToken.None
		);

		Assert.IsNull(edits);
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_WithEdits_ReturnsThemWithoutADocumentIdentifier()
	{
		string filePath = TestPaths.Script("a.lua");

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<TextEditPayload[]>(
				new[] { new { range = new { start = new { line = 0, character = 7 }, end = new { line = 0, character = 7 } }, newText = " " } }
			),
		};

		IReadOnlyList<TextEdit>? edits = await new FormattingProvider(pipeline).GetFormattingEditsAsync(
			new FormattingRequest(TestDocumentUris.Of(filePath), Document, new FormattingOptions { TabSize = 4, InsertSpaces = true }),
			CancellationToken.None
		);

		Assert.IsNotNull(edits);
		Assert.AreEqual(" ", Assert.ContainsSingle(edits).NewText);
	}
}
