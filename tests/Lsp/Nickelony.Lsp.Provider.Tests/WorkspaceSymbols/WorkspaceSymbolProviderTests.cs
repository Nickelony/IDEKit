using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class WorkspaceSymbolProviderTests
{
	private const long Generation = 5;

	private static string UriOf(string name) => FileUriConversion.FromPath(TestPaths.Script(name));

	private static object RangeOf(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	private static WorkspaceSymbolResponse ListOf(params object[] symbols) => TestPayloads.Deserialize<WorkspaceSymbolResponse>(symbols);

	private static WorkspaceSymbolResponse ListOfOneWithoutARange()
	{
		return ListOf(
			new
			{
				name = "Util",
				kind = 5,
				location = new { uri = UriOf("util.test") },
				data = new { id = 17 },
			}
		);
	}

	private static (SynchronizerTestHost Host, WorkspaceSymbolProvider Provider) Create(
		Action<FakeLanguageServerClient> configure,
		LanguageServerFeatureProviderOptions? options = null,
		ILogger? logger = null
	)
	{
		var client = new FakeLanguageServerClient { ConnectionGeneration = Generation, SupportsWorkspaceSymbols = true };

		configure(client);

		var host = new SynchronizerTestHost(client, options, logger);

		return (host, new WorkspaceSymbolProvider(host.Context, host.Runner, host.Lifecycle));
	}

	private static Func<string, object, CancellationToken, Task<object?>> Answer(string method, object? response)
	{
		return (requested, _, _) =>
			requested == method
				? Task.FromResult(response)
				: Task.FromException<object?>(new InvalidOperationException($"Unexpected request '{requested}'."));
	}

	private static async Task<WorkspaceSymbol> ListedWithoutARangeAsync(WorkspaceSymbolProvider provider, CancellationToken cancellationToken)
	{
		IReadOnlyList<WorkspaceSymbol> symbols = await provider
			.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("ut"), cancellationToken)
			.ConfigureAwait(false);

		return symbols.Single();
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_SendsTheQueryAloneAndParsesTheAnswer()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = Answer(
				LspMethodNames.WorkspaceSymbol,

				ListOf(
					new
					{
						name = "spawn",
						kind = 12,
						location = new { uri = UriOf("world.test"), range = RangeOf(4, 9, 14) },
					}
				)
			)
		);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("spa"), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual("""{"query":"spa"}""", host.Client.GetLastRequestParameters(LspMethodNames.WorkspaceSymbol).GetRawText());
			Assert.AreEqual("spawn", symbols.Single().Name);
			Assert.AreEqual(DocumentSymbolKind.Function, symbols.Single().Kind);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WhenTheServerDoesNotAdvertiseTheRequest_AnswersEmptyWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client => client.SupportsWorkspaceSymbols = false);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsEmpty(symbols);
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WhenTheTokenIsAlreadyCanceled_ThrowsWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			using var canceled = new CancellationTokenSource();
			await canceled.CancelAsync().ConfigureAwait(false);

			await Assert
				.ThrowsExactlyAsync<OperationCanceledException>(() =>
					provider.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), canceled.Token)
				)
				.ConfigureAwait(false);

			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WhenTheServerRejectsTheRequest_AnswersEmpty()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = (_, _, _) => throw new LanguageServerRequestRejectedException(-32601, "Not implemented.", null)
		);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsEmpty(symbols);
			Assert.AreEqual(1, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_StampsTheOffersWithTheProviderAndTheGenerationActiveWhenTheRequestWentOut()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			host.Client.SendRequestHandler = (_, _, _) =>
			{
				// The connection is replaced while the server computes: the answer still came from the earlier one.
				host.Client.ConnectionGeneration = Generation + 1;
				return Task.FromResult<object?>(ListOfOneWithoutARange());
			};

			WorkspaceSymbol symbol = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			var offer = (WorkspaceSymbolOffer)symbol.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_StartsAStoppedServerAndAnswersOnceItInitialized()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
		{
			client.IsReady = false;
			client.SendRequestHandler = Answer(LspMethodNames.WorkspaceSymbol, ListOfOneWithoutARange());
		});

		using (host)
		{
			WorkspaceSymbol symbol = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreEqual("Util", symbol.Name);
			Assert.IsGreaterThanOrEqualTo(1, host.Client.StartCallCount);

			// The start replaced the session, so the answer belongs to the new generation.
			Assert.AreEqual(Generation + 1, ((WorkspaceSymbolOffer)symbol.Data!).ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WhenTheServerFailsToStart_AnswersEmptyWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
		{
			client.IsReady = false;
			client.StartResult = false;
		});

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> symbols = await provider
				.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("a"), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsEmpty(symbols);
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WhenTheStartOutlastsTheRequestTimeout_AnswersEmptyAndLeavesTheStartRunning()
	{
		using var logger = new RecordingLogger();

		var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		CancellationToken startToken = CancellationToken.None;

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(
			client =>
			{
				client.IsReady = false;

				client.EnsureStartedAsyncHandler = async cancellationToken =>
				{
					startToken = cancellationToken;
					return await startGate.Task.ConfigureAwait(false);
				};

				client.SendRequestHandler = Answer(LspMethodNames.WorkspaceSymbol, ListOfOneWithoutARange());
			},

			LanguageServerFeatureProviderOptions.Default with
			{
				RequestTimeout = TimeSpan.FromMilliseconds(30),
			},

			logger
		);

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> early = await provider
				.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("ut"), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsEmpty(early);
			Assert.AreEqual(0, host.Client.SendRequestCount);
			Assert.IsFalse(startToken.IsCancellationRequested, "The search must not cancel the start it waited for.");
			Assert.Contains(entry => entry.Level == LogLevel.Debug, logger.Entries);

			startGate.TrySetResult(true);

			// The start the first search left running settles on its own, so the second search finds a ready connection.
			await TestPolling.UntilAsync(() => host.Lifecycle.IsConnectionReady, TestPolling.DefaultTimeout).ConfigureAwait(false);

			WorkspaceSymbol late = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreEqual("Util", late.Name);
		}
	}

	[TestMethod]
	public async Task GetWorkspaceSymbolsAsync_WhenTheCallerCancelsWhileTheServerStarts_ThrowsAndLeavesTheStartRunning()
	{
		var startEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		CancellationToken startToken = CancellationToken.None;

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
		{
			client.IsReady = false;

			client.EnsureStartedAsyncHandler = async cancellationToken =>
			{
				startToken = cancellationToken;
				startEntered.TrySetResult();

				return await startGate.Task.ConfigureAwait(false);
			};
		});

		using (host)
		{
			using var search = new CancellationTokenSource();

			Task<IReadOnlyList<WorkspaceSymbol>> pending = provider.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("ut"), search.Token);

			await startEntered.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
			await search.CancelAsync().ConfigureAwait(false);

			await Assert.ThrowsAsync<OperationCanceledException>(() => pending).ConfigureAwait(false);

			Assert.IsFalse(startToken.IsCancellationRequested, "The cancellation of one search must not cancel the shared start.");

			startGate.TrySetResult(true);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForASymbolThatHasARange_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
		{
			client.SupportsWorkspaceSymbolResolve = true;

			client.SendRequestHandler = Answer(
				LspMethodNames.WorkspaceSymbol,

				ListOf(
					new
					{
						name = "Util",
						kind = 5,
						location = new { uri = UriOf("util.test"), range = RangeOf(1, 0, 4) },
					}
				)
			);
		});

		using (host)
		{
			IReadOnlyList<WorkspaceSymbol> listed = await provider
				.GetWorkspaceSymbolsAsync(new WorkspaceSymbolRequest("ut"), TestContext.CancellationToken)
				.ConfigureAwait(false);

			WorkspaceSymbol resolved = await provider.ResolveAsync(listed.Single(), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed.Single(), resolved);
			Assert.AreEqual(1, host.Client.SendRequestCount, "Only the search went out.");
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForASymbolThatCarriesNoOffer_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client => client.SupportsWorkspaceSymbolResolve = true);

		using (host)
		{
			var bare = new WorkspaceSymbol(
				"Util",
				DocumentSymbolKind.Class,
				new WorkspaceSymbolLocation(TestDocumentUris.Of(TestPaths.Script("util.test")))
			);

			var foreignData = new WorkspaceSymbol(
				"Util",
				DocumentSymbolKind.Class,
				new WorkspaceSymbolLocation(TestDocumentUris.Of(TestPaths.Script("util.test")))
			)
			{
				Data = "not an offer",
			};

			Assert.AreSame(bare, await provider.ResolveAsync(bare, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreSame(foreignData, await provider.ResolveAsync(foreignData, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForAnOfferOfAnotherProvider_ReturnsTheSymbolWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client => client.SupportsWorkspaceSymbolResolve = true);

		using (host)
		{
			var offer = new WorkspaceSymbolOffer(new WorkspaceSymbolPayload { Name = "Util" }, Owner: new object(), ConnectionGeneration: Generation);

			var foreign = new WorkspaceSymbol(
				"Util",
				DocumentSymbolKind.Class,
				new WorkspaceSymbolLocation(TestDocumentUris.Of(TestPaths.Script("util.test")))
			)
			{
				Data = offer,
			};

			Assert.AreSame(foreign, await provider.ResolveAsync(foreign, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(0, host.Client.SendRequestCount);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheServerCannotResolve_ReturnsTheSymbolWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
			client.SendRequestHandler = Answer(LspMethodNames.WorkspaceSymbol, ListOfOneWithoutARange())
		);

		using (host)
		{
			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(1, host.Client.SendRequestCount, "Only the search went out.");
		}
	}

	[TestMethod]
	public async Task ResolveAsync_ForASymbolAnEarlierConnectionListed_ReturnsItWithoutARequest()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
		{
			client.SupportsWorkspaceSymbolResolve = true;
			client.SendRequestHandler = Answer(LspMethodNames.WorkspaceSymbol, ListOfOneWithoutARange());
		});

		using (host)
		{
			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			// The server restarts: the new connection never minted the data of the symbol.
			host.Client.ConnectionGeneration = Generation + 1;

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
			Assert.AreEqual(1, host.Client.SendRequestCount, "Only the search went out.");
		}
	}

	[TestMethod]
	public async Task ResolveAsync_SendsTheListedPayloadBackAndTakesTheRangeOfTheAnswer()
	{
		object? sent = null;

		WorkspaceSymbolPayload answer = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new
			{
				name = "Util",
				kind = 5,
				location = new { uri = UriOf("util.test"), range = RangeOf(7, 6, 10) },
			}
		);

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(client =>
		{
			client.SupportsWorkspaceSymbolResolve = true;

			client.SendRequestHandler = (method, parameters, _) =>
			{
				if (method == LspMethodNames.WorkspaceSymbolResolve)
				{
					sent = parameters;
					return Task.FromResult<object?>(answer);
				}

				return Task.FromResult<object?>(ListOfOneWithoutARange());
			};
		});

		using (host)
		{
			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);
			WorkspaceSymbol resolved = await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(((WorkspaceSymbolOffer)listed.Data!).Payload, sent);
			Assert.AreNotSame(listed, resolved);
			Assert.AreEqual(new TextPositionRange(new TextPosition(7, 6), new TextPosition(7, 10)), resolved.Location.Range);

			var offer = (WorkspaceSymbolOffer)resolved.Data!;

			Assert.AreSame(provider, offer.Owner);
			Assert.AreEqual(Generation, offer.ConnectionGeneration);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheConnectionChangesWhileTheServerComputes_DiscardsTheAnswer()
	{
		WorkspaceSymbolPayload answer = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new
			{
				name = "Util",
				kind = 5,
				location = new { uri = UriOf("util.test"), range = RangeOf(7, 6, 10) },
			}
		);

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			host.Client.SupportsWorkspaceSymbolResolve = true;

			host.Client.SendRequestHandler = (method, _, _) =>
			{
				if (method != LspMethodNames.WorkspaceSymbolResolve)
					return Task.FromResult<object?>(ListOfOneWithoutARange());

				host.Client.ConnectionGeneration = Generation + 1;
				return Task.FromResult<object?>(answer);
			};

			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheAnswerHasNoRangeOrNoSymbol_KeepsTheSymbol()
	{
		WorkspaceSymbolPayload withoutRange = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new
			{
				name = "Util",
				kind = 5,
				location = new { uri = UriOf("util.test") },
			}
		);

		WorkspaceSymbolPayload withoutName = TestPayloads.Deserialize<WorkspaceSymbolPayload>(
			new { kind = 5, location = new { uri = UriOf("util.test"), range = RangeOf(7, 6, 10) } }
		);

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			host.Client.SupportsWorkspaceSymbolResolve = true;

			WorkspaceSymbolPayload? answer = null;

			host.Client.SendRequestHandler = (method, _, _) =>
				Task.FromResult<object?>(method == LspMethodNames.WorkspaceSymbolResolve ? answer : ListOfOneWithoutARange());

			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			answer = withoutRange;
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			answer = withoutName;
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			answer = null;
			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheRequestFails_KeepsTheSymbolAndLogsAWarningWithTheCutName()
	{
		using var logger = new RecordingLogger();

		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(
			_ => { },

			LanguageServerFeatureProviderOptions.Default with
			{
				ServerOutput = new LanguageServerOutputOptions { MaxLoggedTextCharacters = 4 },
			},

			logger
		);

		using (host)
		{
			host.Client.SupportsWorkspaceSymbolResolve = true;

			host.Client.SendRequestHandler = (method, _, _) =>
				method == LspMethodNames.WorkspaceSymbolResolve
					? throw new InvalidOperationException("The server fell over.")
					: Task.FromResult<object?>(
						ListOf(
							new
							{
								name = "VeryLongSymbolName",
								kind = 5,
								location = new { uri = UriOf("util.test") },
							}
						)
					);

			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreSame(listed, await provider.ResolveAsync(listed, TestContext.CancellationToken).ConfigureAwait(false));

			RecordingLogger.LogEntry entry = logger.Entries.Single(candidate => candidate.Level == LogLevel.Warning);

			Assert.Contains("[cut: 18 characters", entry.Message);
			Assert.DoesNotContain("VeryLongSymbolName", entry.Message);
		}
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheCallerCancels_Throws()
	{
		(SynchronizerTestHost host, WorkspaceSymbolProvider provider) = Create(_ => { });

		using (host)
		{
			host.Client.SupportsWorkspaceSymbolResolve = true;

			using var cancellation = new CancellationTokenSource();

			host.Client.SendRequestHandler = (method, _, _) =>
			{
				if (method != LspMethodNames.WorkspaceSymbolResolve)
					return Task.FromResult<object?>(ListOfOneWithoutARange());

				cancellation.Cancel();
				throw new OperationCanceledException(cancellation.Token);
			};

			WorkspaceSymbol listed = await ListedWithoutARangeAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			await Assert.ThrowsAsync<OperationCanceledException>(() => provider.ResolveAsync(listed, cancellation.Token)).ConfigureAwait(false);
		}
	}

	public required TestContext TestContext { get; set; }
}
