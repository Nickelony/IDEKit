using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how the range and on-type formatting requests are sent, gated and read back.</summary>
[TestClass]
public sealed class PartialFormattingProviderTests
{
	private const string Document = "local a=1\nlocal b=2\n";

	private static readonly FormattingOptions s_options = new() { TabSize = 2, InsertSpaces = false };

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	[TestMethod]
	public async Task GetRangeFormattingEditsAsync_SendsTheRangeAsLinesAndCharactersWithTheOptions()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		// The range covers `local b=2`: the second line, from its start to its end.
		await new FormattingProvider(pipeline).GetRangeFormattingEditsAsync(
			new RangeFormattingRequest(documentUri: s_documentUri, documentText: Document, range: new TextRange(10, 9), options: s_options),
			CancellationToken.None
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;
		JsonElement range = request.Parameters.GetProperty("range");

		Assert.AreEqual(LspMethodNames.RangeFormatting, request.Method);
		Assert.AreEqual(1, range.GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(0, range.GetProperty("start").GetProperty("character").GetInt32());
		Assert.AreEqual(1, range.GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual(9, range.GetProperty("end").GetProperty("character").GetInt32());
		Assert.AreEqual(2, request.Parameters.GetProperty("options").GetProperty("tabSize").GetInt32());
		Assert.IsFalse(request.Parameters.GetProperty("options").GetProperty("insertSpaces").GetBoolean());
	}

	[TestMethod]
	public async Task GetRangeFormattingEditsAsync_GatesTheRequestOnTheRangeFormattingCapability()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FormattingProvider(pipeline).GetRangeFormattingEditsAsync(
			new RangeFormattingRequest(documentUri: s_documentUri, documentText: Document, range: new TextRange(0, 3), options: s_options),
			CancellationToken.None
		);

		Func<ILanguageServerClient, bool>? gate = pipeline.SingleRequest.SupportsRequest;

		Assert.IsNotNull(gate);

		using var supported = new FakeLanguageServerClient { SupportsRangeFormatting = true };
		using var whole = new FakeLanguageServerClient { SupportsFormatting = true };

		Assert.IsTrue(gate(supported));
		Assert.IsFalse(gate(whole));
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_SendsTheCaretPositionAndTheTypedCharacter()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		// The caret follows the `}` that was typed at the end of the first line.
		await new FormattingProvider(pipeline).GetOnTypeFormattingEditsAsync(
			new OnTypeFormattingRequest(
				documentUri: s_documentUri,
				documentText: Document,
				caretOffset: 9,
				triggerCharacter: "}",
				options: s_options
			),

			CancellationToken.None
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.OnTypeFormatting, request.Method);
		Assert.AreEqual(new TextPosition(0, 9), request.Position);
		Assert.AreEqual("}", request.Parameters.GetProperty("ch").GetString());
		Assert.AreEqual(0, request.Parameters.GetProperty("position").GetProperty("line").GetInt32());
		Assert.AreEqual(9, request.Parameters.GetProperty("position").GetProperty("character").GetInt32());
		Assert.AreEqual(2, request.Parameters.GetProperty("options").GetProperty("tabSize").GetInt32());
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_GatesTheRequestOnTheOnTypeFormattingCapability()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FormattingProvider(pipeline).GetOnTypeFormattingEditsAsync(
			new OnTypeFormattingRequest(
				documentUri: s_documentUri,
				documentText: Document,
				caretOffset: 0,
				triggerCharacter: "\n",
				options: s_options
			),

			CancellationToken.None
		);

		Func<ILanguageServerClient, bool>? gate = pipeline.SingleRequest.SupportsRequest;

		Assert.IsNotNull(gate);

		using var supported = new FakeLanguageServerClient { SupportsOnTypeFormatting = true };
		using var rangeOnly = new FakeLanguageServerClient { SupportsRangeFormatting = true };

		Assert.IsTrue(gate(supported));
		Assert.IsFalse(gate(rangeOnly));
	}

	[TestMethod]
	public async Task EveryRequest_WithoutAResponse_AnswersNull()
	{
		var provider = new FormattingProvider(new RecordingDocumentRequestPipeline());

		Assert.IsNull(
			await provider.GetRangeFormattingEditsAsync(
				new RangeFormattingRequest(documentUri: s_documentUri, documentText: Document, range: new TextRange(0, 3), options: s_options)
			)
		);

		Assert.IsNull(
			await provider.GetOnTypeFormattingEditsAsync(
				new OnTypeFormattingRequest(
					documentUri: s_documentUri,
					documentText: Document,
					caretOffset: 0,
					triggerCharacter: "}",
					options: s_options
				)
			)
		);
	}

	[TestMethod]
	public async Task EveryRequest_WithEdits_AnswersOneDocumentEditNamedByTheRequest()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<TextEditPayload[]>(
				new[] { new { range = new { start = new { line = 0, character = 7 }, end = new { line = 0, character = 7 } }, newText = " " } }
			),
		};

		var provider = new FormattingProvider(pipeline);

		WorkspaceEdit? range = await provider.GetRangeFormattingEditsAsync(
			new RangeFormattingRequest(documentUri: s_documentUri, documentText: Document, range: new TextRange(0, 9), options: s_options)
		);

		WorkspaceEdit? onType = await provider.GetOnTypeFormattingEditsAsync(
			new OnTypeFormattingRequest(documentUri: s_documentUri, documentText: Document, caretOffset: 9, triggerCharacter: "}", options: s_options)
		);

		foreach (WorkspaceEdit? edit in new[] { range, onType })
		{
			Assert.IsNotNull(edit);
			TextDocumentEdit documentEdit = Assert.ContainsSingle(edit.DocumentEdits);

			Assert.AreEqual(s_documentUri.ToString(), documentEdit.DocumentUri.ToString());
			Assert.AreEqual(" ", Assert.ContainsSingle(documentEdit.TextEdits).NewText);
		}
	}

	[TestMethod]
	public void TheRequests_RejectARangeOrACaretOutsideTheDocument()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new RangeFormattingRequest(documentUri: s_documentUri, documentText: Document, range: new TextRange(15, 10), options: s_options)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = new OnTypeFormattingRequest(
				documentUri: s_documentUri,
				documentText: Document,
				caretOffset: Document.Length + 1,
				triggerCharacter: "}",
				options: s_options
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new OnTypeFormattingRequest(
				documentUri: s_documentUri,
				documentText: Document,
				caretOffset: 0,
				triggerCharacter: null!,
				options: s_options
			)
		);
	}
}
