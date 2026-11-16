using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;
using static Nickelony.Lsp.Provider.Tests.PayloadTestHelpers;
using CompletionItemKind = Nickelony.CodeKit.LanguageFeatures.Completion.CompletionItemKind;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class CompletionItemResolverTests
{
	private const long Generation = 5;
	private const string RequestedText = "spa";

	private static readonly string s_filePath = TestPaths.Script("resolver.test");
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(s_filePath);

	private static readonly CompletionItemPayload s_listed = DeserializeCompletionItemPayload(
		new
		{
			label = "spawn",
			kind = 3,
			data = new { completionId = 7 },
		}
	);

	private static readonly CompletionItemPayload s_answer = DeserializeCompletionItemPayload(
		new
		{
			label = "spawn",
			kind = 3,
			detail = "function spawn(room)",
			documentation = "Spawns an object.",

			additionalTextEdits = new object[]
			{
				new
				{
					range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 0 } },
					newText = "local spawn = require('spawn')\n",
				},
			},
		}
	);

	private static SynchronizerTestHost CreateHost(Action<FakeLanguageServerClient>? configure = null, ILogger? logger = null)
	{
		var client = new FakeLanguageServerClient { ConnectionGeneration = Generation, SupportsCompletionResolve = true };

		configure?.Invoke(client);

		return new SynchronizerTestHost(client, logger: logger);
	}

	private static CompletionItemResolver CreateResolver(SynchronizerTestHost host) => new(host.Context, host.Runner);

	private static Func<CancellationToken, Task<CompletionItem>> CallbackOf(SynchronizerTestHost host, CompletionItemPayload? listed = null)
	{
		CompletionItemPayload listedPayload = listed ?? s_listed;

		CompletionResolveFactory factory =
			CreateResolver(host).CreateFactory(s_document, RequestedText, TextLineMap.Build(RequestedText))
			?? throw new InvalidOperationException("No factory.");

		CompletionItem item =
			CompletionParserTestHelpers.ParseItem(listedPayload, priorityRank: 0, RequestedText) ?? throw new InvalidOperationException("No item.");

		return factory(item, listedPayload, 0);
	}

	[TestMethod]
	public void CreateFactory_WithoutAClient_ReturnsNull()
	{
		(ProviderContext context, RequestRunner runner) = TestProviderContext.CreateWithRunner(client: null);
		Assert.IsNull(new CompletionItemResolver(context, runner).CreateFactory(s_document, RequestedText, TextLineMap.Build(RequestedText)));
	}

	[TestMethod]
	public void CreateFactory_ForAServerThatCannotResolve_ReturnsNull()
	{
		using SynchronizerTestHost host = CreateHost(client => client.SupportsCompletionResolve = false);
		Assert.IsNull(CreateResolver(host).CreateFactory(s_document, RequestedText, TextLineMap.Build(RequestedText)));
	}

	[TestMethod]
	public async Task Callback_WhileTheDocumentHoldsTheRequestedText_AdoptsTheContentAndTheTextEdits()
	{
		using SynchronizerTestHost host = CreateHost(client => client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(s_answer));

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("function spawn(room)", resolved.Detail);
		Assert.AreEqual("Spawns an object.", resolved.Documentation?.Value);
		Assert.HasCount(1, resolved.AdditionalTextEdits);
	}

	[TestMethod]
	public async Task Callback_ForAnAnswerThatOmitsTheKindAndTheFormat_KeepsTheKindAndTheFormatOfTheListedItem()
	{
		CompletionItemPayload listed = DeserializeCompletionItemPayload(
			new
			{
				label = "spawn",
				kind = 3,
				insertTextFormat = 2,
				data = new { completionId = 7 },
			}
		);

		CompletionItemPayload sparse = DeserializeCompletionItemPayload(new { label = "spawn", detail = "function spawn(room)" });

		using SynchronizerTestHost host = CreateHost(client => client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(sparse));

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host, listed)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("function spawn(room)", resolved.Detail);
		Assert.AreEqual(CompletionItemKind.Function, resolved.Kind);
		Assert.AreEqual(CompletionInsertTextFormat.Snippet, resolved.InsertTextFormat);
	}

	[TestMethod]
	public async Task Callback_ForAnAnswerThatNamesTheKindAndTheFormat_TakesThem()
	{
		CompletionItemPayload listed = DeserializeCompletionItemPayload(
			new
			{
				label = "spawn",
				kind = 3,
				insertTextFormat = 2,
				data = new { completionId = 7 },
			}
		);

		CompletionItemPayload named = DeserializeCompletionItemPayload(
			new
			{
				label = "spawn",
				kind = 6,
				insertTextFormat = 1,
			}
		);

		using SynchronizerTestHost host = CreateHost(client => client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(named));

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host, listed)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(CompletionItemKind.Variable, resolved.Kind);
		Assert.AreEqual(CompletionInsertTextFormat.PlainText, resolved.InsertTextFormat);
	}

	[TestMethod]
	public async Task Callback_AfterTheDocumentMovedOn_AdoptsTheContentAndDropsTheTextEdits()
	{
		using SynchronizerTestHost host = CreateHost(client => client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(s_answer));

		host.Documents.Synchronize(s_filePath, RequestedText + ".");

		CompletionItem resolved = await CallbackOf(host)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("function spawn(room)", resolved.Detail);
		Assert.IsEmpty(resolved.AdditionalTextEdits);
	}

	[TestMethod]
	public async Task Callback_ForADocumentThatIsNotTracked_DropsTheTextEdits()
	{
		using SynchronizerTestHost host = CreateHost(client => client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(s_answer));

		CompletionItem resolved = await CallbackOf(host)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("function spawn(room)", resolved.Detail);
		Assert.IsEmpty(resolved.AdditionalTextEdits);
	}

	[TestMethod]
	public async Task Callback_AfterTheConnectionChanged_SendsNothingAndKeepsTheItem()
	{
		int sent = 0;

		using SynchronizerTestHost host = CreateHost(client =>
			client.SendRequestHandler = (_, _, _) =>
			{
				sent++;
				return Task.FromResult<object?>(s_answer);
			}
		);

		host.Documents.Synchronize(s_filePath, RequestedText);

		Func<CancellationToken, Task<CompletionItem>> callback = CallbackOf(host);

		host.Client.ConnectionGeneration = Generation + 1;

		CompletionItem resolved = await callback(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, sent);
		Assert.IsNull(resolved.Detail);
	}

	[TestMethod]
	public async Task Callback_WhenTheConnectionChangesWhileTheServerComputes_DiscardsTheAnswer()
	{
		using SynchronizerTestHost host = CreateHost();

		host.Client.SendRequestHandler = (_, _, _) =>
		{
			host.Client.ConnectionGeneration = Generation + 1;
			return Task.FromResult<object?>(s_answer);
		};

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(resolved.Detail);
		Assert.IsEmpty(resolved.AdditionalTextEdits);
	}

	[TestMethod]
	public async Task Callback_WhenTheRequestFails_KeepsTheItemAndLogsAWarningWithTheCutLabel()
	{
		using var logger = new RecordingLogger();
		using SynchronizerTestHost host = CreateHost(logger: logger);

		host.Client.SendRequestHandler = (_, _, _) => throw new InvalidOperationException("The server fell over.");

		host.Documents.Synchronize(s_filePath, RequestedText);

		CompletionItem resolved = await CallbackOf(host)(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("spawn", resolved.Label);
		Assert.IsNull(resolved.Detail);
		Assert.HasCount(1, logger.Entries.Where(entry => entry.Level == LogLevel.Warning));
	}

	[TestMethod]
	public async Task Callback_WhenTheCallerCancels_Throws()
	{
		using SynchronizerTestHost host = CreateHost();
		using var cancellation = new CancellationTokenSource();

		host.Client.SendRequestHandler = (_, _, _) =>
		{
			cancellation.Cancel();
			throw new OperationCanceledException(cancellation.Token);
		};

		host.Documents.Synchronize(s_filePath, RequestedText);

		await Assert.ThrowsAsync<OperationCanceledException>(() => CallbackOf(host)(cancellation.Token)).ConfigureAwait(false);
	}

	public required TestContext TestContext { get; set; }
}
