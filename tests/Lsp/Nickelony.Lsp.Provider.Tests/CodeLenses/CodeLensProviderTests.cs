using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class CodeLensProviderTests
{
	private const long Generation = 5;

	// The function name `a` stands at character 15 of the first line.
	private const string Document = "local function a() end\nprint(a)";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static CodeLensPayload Payload(object shape) => TestPayloads.Deserialize<CodeLensPayload>(shape);

	private static object RangeOf(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	private static IReadOnlyList<CodeLensPayload> LensWithoutACommand() => [Payload(new { range = RangeOf(0, 15, 15), data = new { id = 17 } })];

	private static (SynchronizerTestHost Host, RecordingDocumentRequestPipeline Pipeline, CodeLensProvider Provider) Create(
		Action<FakeLanguageServerClient>? configure = null,
		ILogger? logger = null
	)
	{
		var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SupportsCodeLenses = true,
			SupportsCodeLensResolve = true,
			ExecuteCommandNames = ["show.references"],
		};

		configure?.Invoke(client);

		var host = new SynchronizerTestHost(client, providerOptions: null, logger);
		var pipeline = new RecordingDocumentRequestPipeline();

		return (host, pipeline, new CodeLensProvider(pipeline, host.Context, host.Runner));
	}

	private static async Task<CodeLens> ListedWithoutACommandAsync(
		RecordingDocumentRequestPipeline pipeline,
		CodeLensProvider provider,
		CancellationToken cancellationToken
	)
	{
		pipeline.Response = LensWithoutACommand();

		IReadOnlyList<CodeLens>? lenses = await provider
			.GetCodeLensesAsync(new CodeLensRequest(s_documentUri, Document), cancellationToken)
			.ConfigureAwait(false);

		return Assert.ContainsSingle(lenses!);
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_SendsTheDocumentAloneGatedOnTheFlag()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create();

		using (host)
		{
			await provider.GetCodeLensesAsync(new CodeLensRequest(s_documentUri, Document), TestContext.CancellationToken).ConfigureAwait(false);

			RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

			Assert.AreEqual(LspMethodNames.CodeLens, request.Method);
			Assert.IsNull(request.Offset);
			Assert.IsNull(request.FallbackValue, "A request that fails must not remove the lenses on show.");

			using var supported = new FakeLanguageServerClient { SupportsCodeLenses = true };
			using var unsupported = new FakeLanguageServerClient { SupportsInlayHints = true };

			Assert.IsTrue(request.SupportsRequest!(supported));
			Assert.IsFalse(request.SupportsRequest!(unsupported));
		}
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_WithoutAResponse_AnswersNull()
	{
		(SynchronizerTestHost host, _, CodeLensProvider provider) = Create();

		using (host)
		{
			Assert.IsNull(
				await provider.GetCodeLensesAsync(new CodeLensRequest(s_documentUri, Document), TestContext.CancellationToken).ConfigureAwait(false)
			);
		}
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_ReadsTheRangeTheTitleAndACommandTheServerExecutes()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<CodeLensPayload>)
					[
						Payload(
							new
							{
								range = RangeOf(0, 15, 15),

								command = new
								{
									title = " 1 reference ",
									command = "show.references",
									arguments = new object[] { 15 },
								},
							}
						),

						Payload(new { range = RangeOf(1, 0, 5), command = new { title = "Docs", command = "client.only" } }),
					];

			IReadOnlyList<CodeLens>? lenses = await provider
				.GetCodeLensesAsync(new CodeLensRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsNotNull(lenses);
			Assert.HasCount(2, lenses);

			Assert.AreEqual(new TextRange(15, 0), lenses[0].Range);
			Assert.AreEqual("1 reference", lenses[0].Title);
			Assert.AreEqual("show.references", lenses[0].Command!.Name);
			Assert.AreEqual(1, lenses[0].Command!.Arguments.Count);

			// A command the server does not execute is the client's to interpret, so the host's run hook receives it.
			Assert.AreEqual(new TextRange(23, 5), lenses[1].Range);
			Assert.AreEqual("Docs", lenses[1].Title);
			Assert.AreEqual("client.only", lenses[1].Command!.Name);
		}
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_LeavesOutALensWithoutAUsableRange_AndKeepsOneWithoutACommand()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create();

		using (host)
		{
			pipeline.Response = (IReadOnlyList<CodeLensPayload>)[Payload(new { data = 1 }), Payload(new { range = RangeOf(0, 15, 15), data = 2 })];

			IReadOnlyList<CodeLens>? lenses = await provider
				.GetCodeLensesAsync(new CodeLensRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			CodeLens lens = Assert.ContainsSingle(lenses!);

			Assert.IsNull(lens.Title);

			var offer = (CodeLensOffer)lens.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForALensWithTextOrAForeignOffer_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, _, CodeLensProvider provider) = Create();

		using (host)
		{
			var titled = new CodeLens(new TextRange(0, 0), "known");
			var bare = new CodeLens(new TextRange(0, 0));

			var foreign = new CodeLens(new TextRange(0, 0))
			{
				Data = new CodeLensOffer(new CodeLensPayload(), Owner: new object(), ConnectionGeneration: Generation),
			};

			Assert.AreSame(titled, await provider.ResolveAsync(titled, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreSame(bare, await provider.ResolveAsync(bare, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreSame(foreign, await provider.ResolveAsync(foreign, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheServerCannotResolveOrTheConnectionChanged_ReturnsTheLensWithoutARequest()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create();

		using (host)
		{
			CodeLens listed = await ListedWithoutACommandAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			host.Client.ConnectionGeneration = Generation + 1;
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			host.Client.ConnectionGeneration = Generation;
			host.Client.SupportsCodeLensResolve = false;

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_SendsTheListedPayloadBackAndTakesTheTextOfTheAnswerKeepingTheRange()
	{
		object? sent = null;

		CodeLensPayload answer = Payload(new { range = RangeOf(9, 9, 9), command = new { title = "2 references", command = "show.references" } });

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create(client =>
			client.SendRequestHandler = (method, parameters, _) =>
			{
				sent = parameters;
				return Task.FromResult<object?>(method == LspMethodNames.CodeLensResolve ? answer : null);
			}
		);

		using (host)
		{
			CodeLens listed = await ListedWithoutACommandAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);
			CodeLens resolved = await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(((CodeLensOffer)listed.Data!).Payload, sent);
			Assert.AreNotSame(listed, resolved);

			// The document can change while the server computes, so the lens keeps the range it was listed with.
			Assert.AreEqual(listed.Range, resolved.Range);
			Assert.AreEqual("2 references", resolved.Title);
			Assert.AreEqual("show.references", resolved.Command!.Name);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheAnswerHasTextAndABlankCommandName_TakesTheTextAndLeavesTheCommandOut()
	{
		using var logger = new RecordingLogger();

		// The shape a server answers for a lens that only shows its text.
		CodeLensPayload answer = Payload(new { range = RangeOf(0, 15, 15), command = new { title = "1 reference", command = "" } });

		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create(
			client => client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(answer),
			logger
		);

		using (host)
		{
			CodeLens listed = await ListedWithoutACommandAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);
			CodeLens resolved = await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreEqual("1 reference", resolved.Title);
			Assert.IsNull(resolved.Command);
			Assert.DoesNotContain(entry => entry.Level == LogLevel.Warning, logger.Entries);
		}
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_ForALensWithTextAndABlankCommandName_KeepsTheTextWithoutACommand()
	{
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create();

		using (host)
		{
			pipeline.Response =
				(IReadOnlyList<CodeLensPayload>)[Payload(new { range = RangeOf(0, 15, 15), command = new { title = "1 reference", command = " " } })];

			IReadOnlyList<CodeLens>? lenses = await provider
				.GetCodeLensesAsync(new CodeLensRequest(s_documentUri, Document), TestContext.CancellationToken)
				.ConfigureAwait(false);

			CodeLens lens = Assert.ContainsSingle(lenses!);

			Assert.AreEqual("1 reference", lens.Title);
			Assert.IsNull(lens.Command);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheAnswerHasNoTextOrTheRequestFails_KeepsTheLens()
	{
		using var logger = new RecordingLogger();
		(SynchronizerTestHost host, RecordingDocumentRequestPipeline pipeline, CodeLensProvider provider) = Create(logger: logger);

		using (host)
		{
			CodeLens listed = await ListedWithoutACommandAsync(pipeline, provider, TestContext.CancellationToken).ConfigureAwait(false);

			host.Client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(Payload(new { range = RangeOf(0, 15, 15) }));
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			host.Client.SendRequestHandler = (_, _, _) => throw new InvalidOperationException("The server fell over.");

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.Contains(entry => entry.Level == LogLevel.Warning, logger.Entries);
		}
	}

	public TestContext TestContext { get; set; } = null!;
}
