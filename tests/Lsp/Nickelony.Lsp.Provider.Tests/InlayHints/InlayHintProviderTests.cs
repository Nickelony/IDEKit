using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class InlayHintProviderTests
{
	private const long Generation = 5;

	// The first argument `1` stands at character 4 of the first line, and the second `2` at character 7.
	private const string Document = "foo(1, 2)\nprint(x)";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static Protocol.InlayHintPayload Payload(object shape) => TestPayloads.Deserialize<Protocol.InlayHintPayload>(shape);

	private static object PositionOf(int line, int character) => new { line, character };

	private static InlayHintRequest Request(TextRange? range = null) => new(s_documentUri, Document, range ?? new TextRange(0, Document.Length));

	private static IReadOnlyList<Protocol.InlayHintPayload> HintWithoutATooltip()
	{
		return
		[
			Payload(
				new
				{
					position = PositionOf(0, 4),
					label = "count:",
					kind = 2,
					data = new { id = 17 },
				}
			),
		];
	}

	private static (SynchronizerTestHost Host, RecordingDocumentRequestPipeline Pipeline, InlayHintProvider Provider) Create(
		Action<FakeLanguageServerClient>? configure = null,
		ILogger? logger = null
	)
	{
		var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SupportsInlayHints = true,
			SupportsInlayHintResolve = true,
		};

		configure?.Invoke(client);

		var host = new SynchronizerTestHost(client, providerOptions: null, logger);
		var pipeline = new RecordingDocumentRequestPipeline();

		return (host, pipeline, new InlayHintProvider(pipeline, host.Context, host.Runner));
	}

	private static async Task<InlayHint> ListedWithoutATooltipAsync(
		RecordingDocumentRequestPipeline pipeline,
		InlayHintProvider provider,
		CancellationToken cancellationToken
	)
	{
		pipeline.Response = HintWithoutATooltip();

		IReadOnlyList<InlayHint>? hints = await provider.GetInlayHintsAsync(Request(), cancellationToken).ConfigureAwait(false);

		return Assert.ContainsSingle(hints!);
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_SendsTheRangeAsLinesAndCharactersGatedOnTheFlag()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			// The range covers the second line.
			await provider.GetInlayHintsAsync(Request(new TextRange(10, 8)), TestContext.CancellationToken).ConfigureAwait(false);

			RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

			Assert.AreEqual(Protocol.LspMethodNames.InlayHint, request.Method);
			Assert.IsNull(request.Offset);
			Assert.IsNull(request.FallbackValue, "A request that fails must not remove the hints on show.");
			Assert.IsNotNull(request.SupportsRequest);

			System.Text.Json.JsonElement range = request.SerializeParameters().GetProperty("range");

			Assert.AreEqual(1, range.GetProperty("start").GetProperty("line").GetInt32());
			Assert.AreEqual(0, range.GetProperty("start").GetProperty("character").GetInt32());
			Assert.AreEqual(1, range.GetProperty("end").GetProperty("line").GetInt32());
			Assert.AreEqual(8, range.GetProperty("end").GetProperty("character").GetInt32());

			using var supported = new FakeLanguageServerClient { SupportsInlayHints = true };
			using var unsupported = new FakeLanguageServerClient { SupportsDocumentLinks = true };

			Assert.IsTrue(request.SupportsRequest(supported));
			Assert.IsFalse(request.SupportsRequest(unsupported));
		}
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_WithoutAResponse_AnswersNull()
	{
		(SynchronizerTestHost host, _, InlayHintProvider provider) = Create();

		using (host)
			Assert.IsNull(await provider.GetInlayHintsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_ReadsTheOffsetTheLabelTheKindThePaddingAndTheTooltip()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<Protocol.InlayHintPayload>)
					[
						Payload(
							new
							{
								position = PositionOf(0, 4),
								label = "count:",
								kind = 2,
								paddingRight = true,
								tooltip = "The count.",
							}
						),

						Payload(
							new
							{
								position = PositionOf(1, 6),
								label = new object[] { new { value = ": " }, new { value = "number" } },
								kind = 1,
								paddingLeft = true,
							}
						),
					];

			IReadOnlyList<InlayHint>? hints = await provider.GetInlayHintsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsNotNull(hints);
			Assert.HasCount(2, hints);

			Assert.AreEqual(4, hints[0].Offset);
			Assert.AreEqual("count:", hints[0].Label);
			Assert.AreEqual(InlayHintKind.Parameter, hints[0].Kind);
			Assert.IsTrue(hints[0].PaddingRight);
			Assert.IsFalse(hints[0].PaddingLeft);
			Assert.AreEqual("The count.", hints[0].Tooltip!.Value);

			Assert.AreEqual(16, hints[1].Offset);
			Assert.AreEqual(": number", hints[1].Label);
			Assert.AreEqual(InlayHintKind.Type, hints[1].Kind);
			Assert.IsTrue(hints[1].PaddingLeft);
			Assert.IsNull(hints[1].Tooltip);
		}
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_TakesTheTooltipsOfTheLabelPartsWhenTheHintHasNone()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<Protocol.InlayHintPayload>)
					[
						Payload(
							new
							{
								position = PositionOf(0, 4),
								label = new object[] { new { value = "a", tooltip = "first" }, new { value = "b", tooltip = "second" } },
							}
						),
					];

			IReadOnlyList<InlayHint>? hints = await provider.GetInlayHintsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreEqual("first\n\nsecond", Assert.ContainsSingle(hints!).Tooltip!.Value);
		}
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_LeavesOutAHintWithoutAPositionALabelOrLabelText()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<Protocol.InlayHintPayload>)
					[
						Payload(new { label = "no position" }),
						Payload(new { position = PositionOf(0, 4) }),
						Payload(new { position = PositionOf(0, 4), label = string.Empty }),
						Payload(new { position = PositionOf(-1, 0), label = "negative" }),
						Payload(new { position = PositionOf(0, 7), label = "kept:" }),
					];

			IReadOnlyList<InlayHint>? hints = await provider.GetInlayHintsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreEqual("kept:", Assert.ContainsSingle(hints!).Label);
		}
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_OffersThePayloadBackToThisProviderOnThisConnection()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			InlayHint hint = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			var offer = (InlayHintOffer)hint.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForAHintWithATooltip_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<Protocol.InlayHintPayload>)
					[
						Payload(
							new
							{
								position = PositionOf(0, 4),
								label = "count:",
								tooltip = "known",
							}
						),
					];

			IReadOnlyList<InlayHint>? hints = await provider.GetInlayHintsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);
			InlayHint hint = Assert.ContainsSingle(hints!);

			Assert.AreSame(hint, await provider.ResolveAsync(hint, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForAHintThatCarriesNoOfferOrAnOfferOfAnotherProvider_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, _, InlayHintProvider provider) = Create();

		using (host)
		{
			var bare = new InlayHint(0, "x");
			var foreignData = new InlayHint(0, "x") { Data = "not an offer" };

			var foreignOffer = new InlayHint(0, "x")
			{
				Data = new InlayHintOffer(new Protocol.InlayHintPayload(), Owner: new object(), ConnectionGeneration: Generation),
			};

			Assert.AreSame(bare, await provider.ResolveAsync(bare, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreSame(foreignData, await provider.ResolveAsync(foreignData, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreSame(foreignOffer, await provider.ResolveAsync(foreignOffer, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheServerCannotResolve_ReturnsTheHintWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create(client =>
			client.SupportsInlayHintResolve = false
		);

		using (host)
		{
			InlayHint listed = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForAHintAnEarlierConnectionListed_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			InlayHint listed = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			// The server restarts: the new connection never minted the data of the hint.
			host.Client.ConnectionGeneration = Generation + 1;

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_SendsTheListedPayloadBackAndTakesTheTooltipOfTheAnswerKeepingTheOffset()
	{
		object? sent = null;

		Protocol.InlayHintPayload answer = Payload(
			new
			{
				position = PositionOf(9, 9),
				label = "other",
				tooltip = "The count.",
			}
		);

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create(client =>
			client.SendRequestHandler = (method, parameters, _) =>
			{
				sent = parameters;
				return Task.FromResult<object?>(method == Protocol.LspMethodNames.InlayHintResolve ? answer : null);
			}
		);

		using (host)
		{
			InlayHint listed = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);
			InlayHint resolved = await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(((InlayHintOffer)listed.Data!).Payload, sent);
			Assert.AreNotSame(listed, resolved);

			// The document can change while the server computes, so the hint keeps the place and the text it was listed with.
			Assert.AreEqual(listed.Offset, resolved.Offset);
			Assert.AreEqual(listed.Label, resolved.Label);
			Assert.AreEqual("The count.", resolved.Tooltip!.Value);

			var offer = (InlayHintOffer)resolved.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheConnectionChangesWhileTheServerComputes_DiscardsTheAnswer()
	{
		Protocol.InlayHintPayload answer = Payload(
			new
			{
				position = PositionOf(0, 4),
				label = "count:",
				tooltip = "The count.",
			}
		);

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			host.Client.SendRequestHandler = (_, _, _) =>
			{
				host.Client.ConnectionGeneration = Generation + 1;
				return Task.FromResult<object?>(answer);
			};

			InlayHint listed = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheAnswerAddsNoTooltip_KeepsTheHint()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create();

		using (host)
		{
			host.Client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(Payload(new { position = PositionOf(0, 4), label = "count:" }));

			InlayHint listed = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheRequestFails_KeepsTheHintAndLogsAWarning()
	{
		using var logger = new RecordingLogger();
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, InlayHintProvider provider) = Create(logger: logger);

		using (host)
		{
			host.Client.SendRequestHandler = (_, _, _) => throw new InvalidOperationException("The server fell over.");

			InlayHint listed = await ListedWithoutATooltipAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.Contains(entry => entry.Level == LogLevel.Warning, logger.Entries);
		}
	}

	public TestContext TestContext { get; set; } = null!;
}
