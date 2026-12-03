using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentColorProviderTests
{
	// The quoted color `#ff8000` stands at characters 11 to 18 of the first line.
	private const string Document = "local c = \"#ff8000\"\nprint(c)";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static ColorInformationPayload ColorAt(
		int line,
		int start,
		int end,
		double red = 1.0,
		double green = 0.5,
		double blue = 0.0,
		double alpha = 1.0
	)
	{
		return TestPayloads.Deserialize<ColorInformationPayload>(
			new
			{
				range = new { start = new { line, character = start }, end = new { line, character = end } },

				color = new
				{
					red,
					green,
					blue,
					alpha,
				},
			}
		);
	}

	private static ColorPresentationPayload Presentation(object shape) => TestPayloads.Deserialize<ColorPresentationPayload>(shape);

	private static object Edit(int start, int end, string newText) =>
		new { range = new { start = new { line = 0, character = start }, end = new { line = 0, character = end } }, newText };

	private static (RecordingDocumentRequestPipeline Pipeline, DocumentColorProvider Provider) Create()
	{
		var pipeline = new RecordingDocumentRequestPipeline();
		return (pipeline, new DocumentColorProvider(pipeline));
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_SendsTheDocumentGatedOnTheFlag()
	{
		(RecordingDocumentRequestPipeline pipeline, DocumentColorProvider provider) = Create();

		await provider.GetDocumentColorsAsync(new DocumentColorRequest(s_documentUri, Document), TestContext.CancellationToken).ConfigureAwait(false);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.DocumentColor, request.Method);
		Assert.IsNull(request.Offset);
		Assert.IsNull(request.FallbackValue, "A request that fails must not remove the colors on show.");

		using var supported = new FakeLanguageServerClient { SupportsDocumentColors = true };
		using var unsupported = new FakeLanguageServerClient { SupportsInlayHints = true };

		Assert.IsTrue(request.SupportsRequest!(supported));
		Assert.IsFalse(request.SupportsRequest!(unsupported));
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_ReadsTheRangeAndTheChannelsOfEachColor()
	{
		(RecordingDocumentRequestPipeline pipeline, DocumentColorProvider provider) = Create();

		pipeline.Response =
			(IReadOnlyList<ColorInformationPayload>)[ColorAt(line: 0, start: 11, end: 18, red: 1.0, green: 0.5, blue: 0.0, alpha: 0.8)];

		IReadOnlyList<DocumentColor>? colors = await provider
			.GetDocumentColorsAsync(new DocumentColorRequest(s_documentUri, Document), TestContext.CancellationToken)
			.ConfigureAwait(false);

		DocumentColor color = Assert.ContainsSingle(colors!);

		Assert.AreEqual(new TextRange(11, 7), color.Range);
		Assert.AreEqual(new RgbColor(Red: 1.0, Green: 0.5, Blue: 0.0, Alpha: 0.8), color.Color);
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_WithoutAResponse_AnswersNull()
	{
		(_, DocumentColorProvider provider) = Create();

		Assert.IsNull(
			await provider
				.GetDocumentColorsAsync(new DocumentColorRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false)
		);
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_LeavesOutAnEntryWithoutARangeOrAChannel_AndClampsAChannelBeyondTheUnitRange()
	{
		(RecordingDocumentRequestPipeline pipeline, DocumentColorProvider provider) = Create();

		pipeline.Response =
			(IReadOnlyList<ColorInformationPayload>)
				[
					TestPayloads.Deserialize<ColorInformationPayload>(
						new
						{
							color = new
							{
								red = 1.0,
								green = 0.0,
								blue = 0.0,
								alpha = 1.0,
							},
						}
					),

					TestPayloads.Deserialize<ColorInformationPayload>(
						new
						{
							range = new { start = new { line = 0, character = 11 }, end = new { line = 0, character = 18 } },

							color = new
							{
								red = 1.0,
								green = 0.0,
								blue = 0.0,
							},
						}
					),

					ColorAt(line: 0, start: 11, end: 18, red: 1.5, green: -0.25, blue: 0.5),
				];

		IReadOnlyList<DocumentColor>? colors = await provider
			.GetDocumentColorsAsync(new DocumentColorRequest(s_documentUri, Document), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(new RgbColor(Red: 1.0, Green: 0.0, Blue: 0.5, Alpha: 1.0), Assert.ContainsSingle(colors!).Color);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_SendsTheColorAndTheRangeAsLinesAndCharacters()
	{
		(RecordingDocumentRequestPipeline pipeline, DocumentColorProvider provider) = Create();

		var request = new ColorPresentationRequest(
			documentUri: s_documentUri,
			documentText: Document,
			range: new TextRange(11, 7),
			color: RgbColor.FromArgb(ArgbColor.FromRgb(255, 0, 0))
		);

		await provider.GetColorPresentationsAsync(request, TestContext.CancellationToken).ConfigureAwait(false);

		RecordingDocumentRequestPipeline.RecordedRequest sent = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.ColorPresentation, sent.Method);
		Assert.IsNotNull(sent.SupportsRequest);

		System.Text.Json.JsonElement parameters = sent.SerializeParameters();

		Assert.AreEqual(1.0, parameters.GetProperty("color").GetProperty("red").GetDouble());
		Assert.AreEqual(0.0, parameters.GetProperty("color").GetProperty("blue").GetDouble());
		Assert.AreEqual(11, parameters.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
		Assert.AreEqual(18, parameters.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_WithoutAResponse_AnswersNoPresentation()
	{
		(_, DocumentColorProvider provider) = Create();

		var request = new ColorPresentationRequest(documentUri: s_documentUri, documentText: Document, range: new TextRange(11, 7), color: default);

		Assert.IsEmpty(await provider.GetColorPresentationsAsync(request, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_ReplacesTheColorRangeWithTheLabelWhenTheServerSendsNoEdit()
	{
		(RecordingDocumentRequestPipeline pipeline, DocumentColorProvider provider) = Create();

		pipeline.Response = (IReadOnlyList<ColorPresentationPayload>)[Presentation(new { label = "#ff0000" })];

		var request = new ColorPresentationRequest(
			documentUri: s_documentUri,
			documentText: Document,
			range: new TextRange(11, 7),
			color: RgbColor.FromArgb(ArgbColor.FromRgb(255, 0, 0))
		);

		IReadOnlyList<ColorPresentation> presentations = await provider
			.GetColorPresentationsAsync(request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		ColorPresentation presentation = Assert.ContainsSingle(presentations);

		Assert.AreEqual("#ff0000", presentation.Label);
		Assert.AreEqual(new TextIncrementalEdit(new TextRange(11, 7), "#ff0000"), presentation.TextEdit);
		Assert.IsEmpty(presentation.AdditionalTextEdits);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_ConvertsTheEditsToOffsets_AndLeavesOutAPresentationWithoutALabelOrAUsableEdit()
	{
		(RecordingDocumentRequestPipeline pipeline, DocumentColorProvider provider) = Create();

		pipeline.Response =
			(IReadOnlyList<ColorPresentationPayload>)
				[
					Presentation(
						new
						{
							label = "rgb(255, 128, 0)",
							textEdit = Edit(11, 18, "rgb(255, 128, 0)"),
							additionalTextEdits = new[] { Edit(0, 0, "-- c\n") },
						}
					),

					Presentation(new { textEdit = Edit(11, 18, "no label") }),

					Presentation(
						new
						{
							label = "no text",
							textEdit = new { range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 1 } } },
						}
					),

					Presentation(new { label = "bad extra", additionalTextEdits = new object[] { new { newText = "x" } } }),
				];

		var request = new ColorPresentationRequest(
			documentUri: s_documentUri,
			documentText: Document,
			range: new TextRange(11, 7),
			color: RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0))
		);

		IReadOnlyList<ColorPresentation> presentations = await provider
			.GetColorPresentationsAsync(request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		ColorPresentation presentation = Assert.ContainsSingle(presentations);

		Assert.AreEqual(new TextIncrementalEdit(new TextRange(11, 7), "rgb(255, 128, 0)"), presentation.TextEdit);
		Assert.AreEqual(new TextIncrementalEdit(new TextRange(0, 0), "-- c\n"), Assert.ContainsSingle(presentation.AdditionalTextEdits));
	}

	public TestContext TestContext { get; set; } = null!;
}
