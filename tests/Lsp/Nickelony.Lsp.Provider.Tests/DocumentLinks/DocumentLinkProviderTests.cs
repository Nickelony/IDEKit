using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentLinkProviderTests
{
	private const long Generation = 5;

	// The module name `lib.util` spans characters 22 to 30 of the first line.
	private const string Document = "local util = require('lib.util')\nprint(util)";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static string UriOf(string name) => FileUriConversion.FromPath(TestPaths.Script(name));

	private static DocumentLinkPayload Payload(object shape) => TestPayloads.Deserialize<DocumentLinkPayload>(shape);

	private static object RangeOf(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	private static IReadOnlyList<DocumentLinkPayload> LinkWithoutATarget() => [Payload(new { range = RangeOf(0, 22, 30), data = new { id = 17 } })];

	private static (SynchronizerTestHost Host, RecordingDocumentRequestPipeline Pipeline, DocumentLinkProvider Provider) Create(
		Action<FakeLanguageServerClient>? configure = null,
		LanguageServerFeatureProviderOptions? options = null,
		ILogger? logger = null
	)
	{
		var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SupportsDocumentLinks = true,
			SupportsDocumentLinkResolve = true,
		};

		configure?.Invoke(client);

		var host = new SynchronizerTestHost(client, options, logger);
		var pipeline = new RecordingDocumentRequestPipeline();

		return (host, pipeline, new DocumentLinkProvider(pipeline, host.Context, host.Runner));
	}

	private static async Task<DocumentLink> ListedWithoutATargetAsync(
		RecordingDocumentRequestPipeline pipeline,
		DocumentLinkProvider provider,
		CancellationToken cancellationToken
	)
	{
		pipeline.Response = LinkWithoutATarget();

		IReadOnlyList<DocumentLink>? links = await provider
			.GetDocumentLinksAsync(new DocumentLinkRequest(s_documentUri, Document), cancellationToken)
			.ConfigureAwait(false);

		return Assert.ContainsSingle(links!);
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_SendsTheDocumentAloneGatedOnTheFlag()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			await provider
				.GetDocumentLinksAsync(new DocumentLinkRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

			Assert.AreEqual(LspMethodNames.DocumentLink, request.Method);
			Assert.IsNull(request.Offset);
			Assert.IsNull(request.FallbackValue, "A request that fails must not remove the links on show.");
			Assert.IsNotNull(request.SupportsRequest);

			using var supported = new FakeLanguageServerClient { SupportsDocumentLinks = true };
			using var unsupported = new FakeLanguageServerClient { SupportsSelectionRanges = true };

			Assert.IsTrue(request.SupportsRequest(supported));
			Assert.IsFalse(request.SupportsRequest(unsupported));
		}
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_WithoutAResponse_AnswersNull()
	{
		(SynchronizerTestHost host, _, DocumentLinkProvider provider) = Create();

		using (host)
		{
			Assert.IsNull(
				await provider
					.GetDocumentLinksAsync(new DocumentLinkRequest(s_documentUri, Document), TestContext.CancellationToken)
					.ConfigureAwait(false)
			);
		}
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_ReadsTheRangeTheTargetAndTheTooltip()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<DocumentLinkPayload>)
					[
						Payload(
							new
							{
								range = RangeOf(0, 22, 30),
								target = UriOf("lib/util.lua"),
								tooltip = "  Open util  ",
							}
						),

						Payload(new { range = RangeOf(1, 0, 5), target = "https://example.test/docs" }),
					];

			IReadOnlyList<DocumentLink>? links = await provider
				.GetDocumentLinksAsync(new DocumentLinkRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsNotNull(links);
			Assert.HasCount(2, links);

			Assert.AreEqual(new TextRange(22, 8), links[0].Range);
			Assert.AreEqual("lib.util", Document.Substring(links[0].Range.Offset, links[0].Range.Length));
			Assert.IsTrue(links[0].Target!.IsFile);
			Assert.AreEqual("Open util", links[0].Tooltip);

			Assert.AreEqual(new TextRange(33, 5), links[1].Range);
			Assert.AreEqual("https", links[1].Target!.Scheme);
			Assert.IsNull(links[1].Tooltip);
		}
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_LeavesOutALinkWithoutARangeAnEmptyRangeOrATargetThatNamesNoDocument()
	{
		using var logger = new RecordingLogger();
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create(logger: logger);

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<DocumentLinkPayload>)
					[
						Payload(new { target = UriOf("a.lua") }),
						Payload(new { range = RangeOf(0, 3, 3), target = UriOf("a.lua") }),
						Payload(new { range = RangeOf(0, 22, 30), target = "no scheme here" }),
						Payload(new { range = RangeOf(0, 22, 30), target = UriOf("kept.lua") }),
					];

			IReadOnlyList<DocumentLink>? links = await provider
				.GetDocumentLinksAsync(new DocumentLinkRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual(UriOf("kept.lua"), Assert.ContainsSingle(links!).Target!.ToString());
			Assert.Contains(entry => entry.Level == LogLevel.Debug, logger.Entries);
		}
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_KeepsALinkWithoutATargetAndOffersItsPayloadBackToThisProviderOnThisConnection()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			DocumentLink link = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsNull(link.Target);

			var offer = (DocumentLinkOffer)link.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForALinkWithATarget_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			pipeline.Response = (IReadOnlyList<DocumentLinkPayload>)[Payload(new { range = RangeOf(0, 22, 30), target = UriOf("lib/util.lua") })];

			IReadOnlyList<DocumentLink>? links = await provider
				.GetDocumentLinksAsync(new DocumentLinkRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			DocumentLink link = Assert.ContainsSingle(links!);

			Assert.AreSame(link, await provider.ResolveAsync(link, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForALinkThatCarriesNoOffer_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, _, DocumentLinkProvider provider) = Create();

		using (host)
		{
			var bare = new DocumentLink(new TextRange(0, 3));
			var foreignData = new DocumentLink(new TextRange(0, 3)) { Data = "not an offer" };

			Assert.AreSame(bare, await provider.ResolveAsync(bare, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreSame(foreignData, await provider.ResolveAsync(foreignData, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForAnOfferOfAnotherProvider_ReturnsTheLinkWithoutARequest()
	{
		(SynchronizerTestHost host, _, DocumentLinkProvider provider) = Create();

		using (host)
		{
			var foreign = new DocumentLink(new TextRange(0, 3))
			{
				Data = new DocumentLinkOffer(new DocumentLinkPayload(), Owner: new object(), ConnectionGeneration: Generation),
			};

			Assert.AreSame(foreign, await provider.ResolveAsync(foreign, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheServerCannotResolve_ReturnsTheLinkWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create(client =>
			client.SupportsDocumentLinkResolve = false
		);

		using (host)
		{
			DocumentLink listed = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForALinkAnEarlierConnectionListed_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			DocumentLink listed = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			// The server restarts: the new connection never minted the data of the link.
			host.Client.ConnectionGeneration = Generation + 1;

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_SendsTheListedPayloadBackAndTakesTheTargetOfTheAnswerKeepingTheRange()
	{
		object? sent = null;

		DocumentLinkPayload answer = Payload(
			new
			{
				range = RangeOf(5, 0, 1),
				target = UriOf("lib/util.lua"),
				tooltip = "Open util",
			}
		);

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create(client =>
			client.SendRequestHandler = (method, parameters, _) =>
			{
				sent = parameters;
				return Task.FromResult<object?>(method == LspMethodNames.DocumentLinkResolve ? answer : null);
			}
		);

		using (host)
		{
			DocumentLink listed = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);
			DocumentLink resolved = await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(((DocumentLinkOffer)listed.Data!).Payload, sent);
			Assert.AreNotSame(listed, resolved);

			// The document can change while the server computes, so the link keeps the range it was listed with.
			Assert.AreEqual(listed.Range, resolved.Range);
			Assert.IsTrue(resolved.Target!.IsFile);
			Assert.AreEqual("Open util", resolved.Tooltip);

			var offer = (DocumentLinkOffer)resolved.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheConnectionChangesWhileTheServerComputes_DiscardsTheAnswer()
	{
		DocumentLinkPayload answer = Payload(new { range = RangeOf(0, 22, 30), target = UriOf("lib/util.lua") });

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			host.Client.SendRequestHandler = (_, _, _) =>
			{
				host.Client.ConnectionGeneration = Generation + 1;
				return Task.FromResult<object?>(answer);
			};

			DocumentLink listed = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheAnswerHasNoUsableTarget_KeepsTheLink()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create();

		using (host)
		{
			DocumentLinkPayload? answer = null;

			host.Client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(answer);

			DocumentLink listed = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			answer = Payload(new { range = RangeOf(0, 22, 30) });
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			answer = Payload(new { range = RangeOf(0, 22, 30), target = "no scheme here" });
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			answer = null;
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheRequestFails_KeepsTheLinkAndLogsAWarning()
	{
		using var logger = new RecordingLogger();
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, DocumentLinkProvider provider) = Create(logger: logger);

		using (host)
		{
			host.Client.SendRequestHandler = (_, _, _) => throw new InvalidOperationException("The server fell over.");

			DocumentLink listed = await ListedWithoutATargetAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.Contains(entry => entry.Level == LogLevel.Warning, logger.Entries);
		}
	}

	public TestContext TestContext { get; set; } = null!;
}
