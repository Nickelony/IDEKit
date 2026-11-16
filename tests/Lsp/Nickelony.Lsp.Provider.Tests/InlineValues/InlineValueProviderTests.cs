using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class InlineValueProviderTests
{
	// The lines start at the offsets 0, 12 and 28.
	private const string Document = "local a = 1\nlocal b = a + a\nprint(b)";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static InlineValuePayload Payload(object shape) => TestPayloads.Deserialize<InlineValuePayload>(shape);

	private static object RangeAt(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	private static InlineValueRequest Request()
	{
		return new InlineValueRequest(
			documentUri: s_documentUri,
			documentText: Document,
			range: new TextRange(0, Document.Length),
			context: new InlineValueContext(FrameId: 7, StoppedLocation: new TextRange(12, 0))
		);
	}

	private static (RecordingDocumentRequestPipeline Pipeline, InlineValueProvider Provider) Create()
	{
		var pipeline = new RecordingDocumentRequestPipeline();
		return (pipeline, new InlineValueProvider(pipeline));
	}

	[TestMethod]
	public async Task GetInlineValuesAsync_SendsTheRangeAndTheStoppedLocationGatedOnTheFlag()
	{
		(RecordingDocumentRequestPipeline pipeline, InlineValueProvider provider) = Create();

		await provider.GetInlineValuesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.InlineValue, request.Method);
		Assert.IsNull(request.Offset);
		Assert.IsNull(request.FallbackValue, "A request that fails must not remove the values on show.");

		System.Text.Json.JsonElement parameters = request.SerializeParameters();

		Assert.AreEqual(2, parameters.GetProperty("range").GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual(7, parameters.GetProperty("context").GetProperty("frameId").GetInt32());

		System.Text.Json.JsonElement stopped = parameters.GetProperty("context").GetProperty("stoppedLocation");

		Assert.AreEqual(1, stopped.GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(0, stopped.GetProperty("start").GetProperty("character").GetInt32());

		using var supported = new FakeLanguageServerClient { SupportsInlineValues = true };
		using var unsupported = new FakeLanguageServerClient { SupportsLinkedEditing = true };

		Assert.IsTrue(request.SupportsRequest!(supported));
		Assert.IsFalse(request.SupportsRequest!(unsupported));
	}

	[TestMethod]
	public async Task GetInlineValuesAsync_ReadsTheThreeShapesAsOffsets()
	{
		(RecordingDocumentRequestPipeline pipeline, InlineValueProvider provider) = Create();

		pipeline.Response =
			(IReadOnlyList<InlineValuePayload>)
				[
					Payload(new { range = RangeAt(0, 6, 7), text = "a = 1" }),

					Payload(
						new
						{
							range = RangeAt(1, 10, 11),
							variableName = "a",
							caseSensitiveLookup = true,
						}
					),

					Payload(new { range = RangeAt(1, 14, 15), caseSensitiveLookup = false }),
					Payload(new { range = RangeAt(2, 6, 7), expression = "b * 2" }),
					Payload(new { range = RangeAt(1, 10, 15) }),
				];

		IReadOnlyList<InlineValue>? values = await provider.GetInlineValuesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNotNull(values);
		Assert.HasCount(5, values);

		Assert.AreEqual(new InlineValue(new TextRange(6, 1), InlineValueKind.Text, "a = 1"), values[0]);
		Assert.AreEqual(new InlineValue(new TextRange(22, 1), InlineValueKind.VariableLookup, "a") { IsCaseSensitive = true }, values[1]);

		// A lookup without a name looks up the text of its range, and an expression without one evaluates it.
		Assert.AreEqual(new InlineValue(new TextRange(26, 1), InlineValueKind.VariableLookup, "a"), values[2]);
		Assert.AreEqual(new InlineValue(new TextRange(34, 1), InlineValueKind.EvaluatableExpression, "b * 2"), values[3]);
		Assert.AreEqual(new InlineValue(new TextRange(22, 5), InlineValueKind.EvaluatableExpression, "a + a"), values[4]);
	}

	[TestMethod]
	public async Task GetInlineValuesAsync_DropsTheEntriesItCannotUse_OneByOne()
	{
		(RecordingDocumentRequestPipeline pipeline, InlineValueProvider provider) = Create();

		pipeline.Response =
			(IReadOnlyList<InlineValuePayload>)
				[
					// No range, an empty text, an empty variable name, an empty expression and a range that ends before it starts.
					Payload(new { text = "x" }),
					Payload(new { range = RangeAt(0, 6, 7), text = "" }),

					Payload(
						new
						{
							range = RangeAt(0, 6, 7),
							variableName = "",
							caseSensitiveLookup = true,
						}
					),

					Payload(new { range = RangeAt(0, 6, 7), expression = "" }),
					Payload(new { range = RangeAt(1, 5, 2), text = "y" }),
					Payload(new { range = RangeAt(0, 6, 7), text = "kept" }),
				];

		IReadOnlyList<InlineValue>? values = await provider.GetInlineValuesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("kept", Assert.ContainsSingle(values!).Text);
	}

	[TestMethod]
	public async Task GetInlineValuesAsync_AnEmptyResponse_ListsNothing_AndNoResponseAnswersNull()
	{
		(RecordingDocumentRequestPipeline pipeline, InlineValueProvider provider) = Create();

		Assert.IsNull(await provider.GetInlineValuesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));

		pipeline.Response = (IReadOnlyList<InlineValuePayload>)[];

		Assert.IsEmpty((await provider.GetInlineValuesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false))!);
	}

	public TestContext TestContext { get; set; } = null!;
}
