using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the search that reports the symbols a server streams under a partial-result token before it answers.
/// </summary>
[TestClass]
public sealed class WorkspaceSymbolProviderStreamingTests
{
	private static string UriOf(string name) => FileUriConversion.FromPath(TestPaths.Script(name));

	private static object Symbol(string name, string file)
	{
		return new
		{
			name,
			kind = 12,
			location = new { uri = UriOf(file), range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 3 } } },
		};
	}

	private static JsonElement Batch(params object[] symbols) => JsonSerializer.SerializeToElement(symbols);

	private static string TokenOf(object parameters) =>
		((WorkspaceSymbolParams)parameters).PartialResultToken ?? throw new InvalidOperationException("No token.");

	private static (SynchronizerTestHost Host, WorkspaceSymbolProvider Provider) Create(Action<FakeLanguageServerClient> configure)
	{
		var client = new FakeLanguageServerClient { ConnectionGeneration = 5, SupportsWorkspaceSymbols = true };

		configure(client);

		var host = new SynchronizerTestHost(client);

		return (host, new WorkspaceSymbolProvider(host.Context, host.Runner, host.Lifecycle));
	}

	private static Func<string, object, CancellationToken, Task<object?>> StreamThenAnswer(
		FakeLanguageServerClient client,
		JsonElement[] batches,
		object? response = null
	)
	{
		return (_, parameters, _) =>
		{
			foreach (JsonElement batch in batches)
				Assert.IsTrue(client.PartialResults.Stream(TokenOf(parameters), batch));

			return Task.FromResult<object?>(response ?? TestPayloads.Deserialize<WorkspaceSymbolResponse>(Array.Empty<object>()));
		};
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_SendsATokenAndReportsEachBatchBeforeTheResponse()
	{
		var reports = new List<string[]>();

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			host.Client.SendRequestHandler = StreamThenAnswer(
				host.Client,
				[Batch(Symbol("alpha", "a.test"), Symbol("beta", "b.test")), Batch(Symbol("gamma", "c.test"))]
			);

			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.StreamWorkspaceSymbolsAsync(
					new WorkspaceSymbolRequest("a"),
					new RecordingProgress(batch => reports.Add([.. batch.Select(symbol => symbol.Name)])),
					TestContext.CancellationToken
				)
				.ConfigureAwait(false);

			JsonElement sent = host.Client.GetLastRequestParameters(LspMethodNames.WorkspaceSymbol);

			Assert.AreEqual("a", sent.GetProperty("query").GetString());
			Assert.IsFalse(string.IsNullOrEmpty(sent.GetProperty("partialResultToken").GetString()));
			Assert.AreEqual(2, reports.Count);
			Assert.AreSequenceEqual(["alpha", "beta"], reports[0]);
			Assert.AreSequenceEqual(["gamma"], reports[1]);
			Assert.AreSequenceEqual(["alpha", "beta", "gamma"], [.. symbols.Select(symbol => symbol.Name)]);
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_ReturnsTheStreamedSymbolsFollowedByTheSymbolsOfTheResponse()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			host.Client.SendRequestHandler = StreamThenAnswer(
				host.Client,
				[Batch(Symbol("streamed", "a.test"))],
				TestPayloads.Deserialize<WorkspaceSymbolResponse>(new[] { Symbol("answered", "b.test") })
			);

			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), new RecordingProgress(_ => { }), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreSequenceEqual(["streamed", "answered"], [.. symbols.Select(symbol => symbol.Name)]);
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_ForAServerThatIgnoresTheToken_ReportsNothingAndReturnsTheResponse()
	{
		int reports = 0;

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = (_, _, _) =>
				Task.FromResult<object?>(TestPayloads.Deserialize<WorkspaceSymbolResponse>(new[] { Symbol("whole", "a.test") }))
		);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("w"), new RecordingProgress(_ => reports++), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual(0, reports);
			Assert.AreEqual("whole", symbols.Single().Name);
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_DropsASymbolOfAnotherMachineBeforeItReportsTheBatch()
	{
		var reported = new List<string>();

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			object remote = new
			{
				name = "remote",
				kind = 12,

				location = new
				{
					uri = "file://server/share/remote.test",
					range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 3 } },
				},
			};

			host.Client.SendRequestHandler = StreamThenAnswer(host.Client, [Batch(remote, Symbol("local", "a.test")), Batch(remote)]);

			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.StreamWorkspaceSymbolsAsync(
					new WorkspaceSymbolRequest("l"),
					new RecordingProgress(batch => reported.AddRange(batch.Select(symbol => symbol.Name))),
					TestContext.CancellationToken
				)
				.ConfigureAwait(false);

			Assert.AreSequenceEqual(["local"], reported);
			Assert.AreSequenceEqual(["local"], [.. symbols.Select(symbol => symbol.Name)]);
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_EndsTheSubscriptionWhenTheResponseArrives()
	{
		string? token = null;

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = (_, parameters, _) =>
			{
				token = TokenOf(parameters);
				return Task.FromResult<object?>(TestPayloads.Deserialize<WorkspaceSymbolResponse>(Array.Empty<object>()));
			}
		);

		using (host)
		{
			await provider
				.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), new RecordingProgress(_ => { }), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual(0, host.Client.PartialResults.SubscriptionCount);
			Assert.IsFalse(host.Client.PartialResults.Stream(token!, Batch(Symbol("late", "b.test"))));
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_WhenTheRequestFailsAfterABatch_ReturnsTheBatch()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = (_, parameters, _) =>
			{
				client.PartialResults.Stream(TokenOf(parameters), Batch(Symbol("alpha", "a.test")));
				throw new LanguageServerRequestRejectedException(-32603, "The server fell over.", null);
			}
		);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), new RecordingProgress(_ => { }), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual("alpha", symbols.Single().Name);
			Assert.AreEqual(0, host.Client.PartialResults.SubscriptionCount);
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_WhenTheCallerCancels_EndsTheSubscription()
	{
		using var cancellation = new CancellationTokenSource();

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = (_, _, token) =>
			{
				cancellation.Cancel();
				token.ThrowIfCancellationRequested();

				return Task.FromResult<object?>(null);
			}
		);

		using (host)
		{
			await Assert
				.ThrowsAsync<OperationCanceledException>(() =>
					provider.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), new RecordingProgress(_ => { }), cancellation.Token)
				)
				.ConfigureAwait(false);

			Assert.AreEqual(0, host.Client.PartialResults.SubscriptionCount);
		}
	}

	[TestMethod]
	public async Task StreamWorkspaceSymbolsAsync_WhenTheServerDoesNotAdvertiseTheRequest_ReportsNothingAndSendsNoRequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client => client.SupportsWorkspaceSymbols = false);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.StreamWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), new RecordingProgress(_ => { }), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsEmpty(symbols);
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_SendsNoTokenAndSubscribesToNothing()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = (_, _, _) =>
				Task.FromResult<object?>(TestPayloads.Deserialize<WorkspaceSymbolResponse>(Array.Empty<object>()))
		);

		using (host)
		{
			await provider.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(host.Client.GetLastRequestParameters(LspMethodNames.WorkspaceSymbol).TryGetProperty("partialResultToken", out _));
			Assert.AreEqual(0, host.Client.PartialResults.SubscriptionCount);
		}
	}

	public required TestContext TestContext { get; set; }

	private sealed class RecordingProgress(Action<IReadOnlyList<WorkspaceSymbol>> record) : IProgress<IReadOnlyList<WorkspaceSymbol>>
	{
		public void Report(IReadOnlyList<WorkspaceSymbol> value) => record(value);
	}
}
