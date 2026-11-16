using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the per-document request runner's supersession, failure classification and bounded fan-out directly.
/// </summary>
[TestClass]
public sealed class PerDocumentRequestCoordinatorTests
{
	private sealed class TestHost
	{
		internal TestHost(ILogger? logger = null, int maxConcurrentRequests = 4)
		{
			Runner = new(
				Documents,
				Disposal,
				maxConcurrentRequests,
				requestKind: "widget",
				cachedNoun: "widgets",
				providerDisplayName: "Test",
				options: LanguageServerFeatureProviderOptions.Default,
				timeProvider: Time,
				logger: logger ?? NullLogger.Instance
			);
		}

		internal MirroredDocumentTracker Documents { get; } = new();

		internal ProviderLifetime Disposal { get; } = new();

		internal FakeTimeProvider Time { get; } = new();

		internal PerDocumentRequestCoordinator Runner { get; }

		/// <summary>Advances the clock by one retry wait, once the coordinator is waiting for it.</summary>
		/// <param name="retry">
		/// The zero-based index of the retry wait in <see cref="PerDocumentRequestCoordinator.RetryDelays"/>.
		/// </param>
		internal async Task AdvanceThroughRetryWaitAsync(int retry)
		{
			await TestPolling
				.UntilAsync(() => Time.ArmedTimerCount == 1, TestPolling.DefaultTimeout, "The coordinator must be waiting for its retry.")
				.ConfigureAwait(false);

			Time.Advance(PerDocumentRequestCoordinator.RetryDelays[retry]);
		}

		internal MirroredDocumentSnapshot Open(string fileName)
		{
			string filePath = TestPaths.Script(fileName);

			Documents.Synchronize(filePath, "content", leases: DocumentLeaseKinds.Open);

			return Documents.GetDocumentSnapshot(filePath) ?? throw new InvalidOperationException("The document was not tracked.");
		}
	}

	[TestMethod]
	public async Task RunAsync_PassesAFreshTokenThatCancelCancels()
	{
		var fixture = new TestHost();

		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task run = fixture.Runner.RunAsync(
			document,

			async token =>
			{
				started.SetResult(token);
				await release.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		CancellationToken observed = await started.Task.ConfigureAwait(false);

		Assert.IsFalse(observed.IsCancellationRequested);

		fixture.Runner.Cancel(document.DocumentUri);

		Assert.IsTrue(observed.IsCancellationRequested);

		release.SetResult();
		await run.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunAsync_ForTheSamePath_CancelsThePreviousRequestAndBothSettleQuietly()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		var firstToken = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task first = fixture.Runner.RunAsync(
			document,

			async token =>
			{
				firstToken.SetResult(token);
				await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		CancellationToken observed = await firstToken.Task.ConfigureAwait(false);

		await fixture.Runner.RunAsync(document, static _ => Task.FromResult(true), CancellationToken.None).ConfigureAwait(false);
		await first.ConfigureAwait(false);

		Assert.IsTrue(observed.IsCancellationRequested);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheCallerCancels_PropagatesTheCancellation()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		using var callerSource = new CancellationTokenSource();

		callerSource.Cancel();

		await Assert
			.ThrowsAsync<OperationCanceledException>(() =>
				fixture.Runner.RunAsync(
					document,

					static async token =>
					{
						await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
						return true;
					},

					callerSource.Token
				)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheRequestThrows_LogsAWarningNamingTheRequest()
	{
		using var logger = new RecordingLogger();
		var fixture = new TestHost(logger);

		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		await fixture
			.Runner.RunAsync(document, static _ => throw new InvalidOperationException("request failure"), CancellationToken.None)
			.ConfigureAwait(false);

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("Test widget request failed", entry.Message);
		Assert.Contains("keeping the previously cached widgets", entry.Message);
	}

	[TestMethod]
	[DataRow(typeof(IOException))]
	[DataRow(typeof(LanguageServerConnectionUnavailableException))]
	public async Task RunAsync_WhenTheConnectionFailsBehindTheRequestRunner_SettlesWithoutALog(Type failure)
	{
		using var logger = new RecordingLogger();
		var fixture = new TestHost(logger);

		var client = new FakeLanguageServerClient { SendRequestHandler = (_, _, _) => throw (Exception)Activator.CreateInstance(failure)! };
		(_, RequestRunner requestRunner) = TestProviderContext.CreateWithRunner(client);

		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		await fixture
			.Runner.RunAsync(
				document,

				async token =>
				{
					await requestRunner
						.SendAsync(
							TestRequests.Untyped<string>("textDocument/hover", new object()),
							fallbackValue: "fallback",
							cancellationToken: token
						)
						.ConfigureAwait(false);

					return true;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		// The runner turns a connection failure into its fallback value, so the coordinator has nothing to classify or log.
		Assert.IsEmpty(logger.Entries);
		Assert.AreEqual(2, client.SendRequestCount);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheRequestFailsOnTheConnection_LogsAtDebug()
	{
		using var logger = new RecordingLogger();
		var fixture = new TestHost(logger);

		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		await fixture.Runner.RunAsync(document, static _ => throw new IOException("pipe closed"), CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(LogLevel.Debug, logger.Entries.Single().Level);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheClientIsDisposedUnderALiveProvider_LogsAtDebug()
	{
		using var logger = new RecordingLogger();
		var fixture = new TestHost(logger);

		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		await fixture
			.Runner.RunAsync(document, static _ => throw new ObjectDisposedException("client"), CancellationToken.None)
			.ConfigureAwait(false);

		Assert.AreEqual(LogLevel.Debug, logger.Entries.Single().Level);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheRequestRacesDisposal_LogsNothing()
	{
		using var logger = new RecordingLogger();
		var fixture = new TestHost(logger);

		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		fixture.Disposal.Signal();

		await fixture
			.Runner.RunAsync(document, static _ => throw new ObjectDisposedException("client"), CancellationToken.None)
			.ConfigureAwait(false);

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public async Task RunAsync_AfterCancelAll_StartsTheRequestWithACanceledToken()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		fixture.Runner.CancelAll();

		bool wasCanceled = false;

		await fixture
			.Runner.RunAsync(
				document,

				token =>
				{
					wasCanceled = token.IsCancellationRequested;
					return Task.FromResult(true);
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsTrue(wasCanceled);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheRequestDoesNotSettle_RunsItAgainOncePerRetryDelay()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		int attempts = 0;

		Task run = fixture.Runner.RunAsync(
			document,

			_ =>
			{
				Interlocked.Increment(ref attempts);
				return Task.FromResult(false);
			},

			CancellationToken.None
		);

		for (int retry = 0; retry < PerDocumentRequestCoordinator.RetryDelays.Count; retry++)
			await fixture.AdvanceThroughRetryWaitAsync(retry).ConfigureAwait(false);

		await run.ConfigureAwait(false);

		Assert.AreEqual(1 + PerDocumentRequestCoordinator.RetryDelays.Count, Volatile.Read(ref attempts));
	}

	[TestMethod]
	public async Task RunAsync_WaitsEachRetryDelayOnTheTimeProvider()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		int attempts = 0;

		Task run = fixture.Runner.RunAsync(
			document,

			_ =>
			{
				Interlocked.Increment(ref attempts);
				return Task.FromResult(false);
			},

			CancellationToken.None
		);

		TimeSpan firstDelay = PerDocumentRequestCoordinator.RetryDelays[0];

		await TestPolling
			.UntilAsync(() => fixture.Time.ArmedTimerCount == 1, TestPolling.DefaultTimeout, "The coordinator must be waiting for its retry.")
			.ConfigureAwait(false);

		fixture.Time.Advance(firstDelay - TimeSpan.FromMilliseconds(1));

		Assert.AreEqual(1, Volatile.Read(ref attempts), "The retry must wait the whole delay.");

		fixture.Time.Advance(TimeSpan.FromMilliseconds(1));

		await TestPolling
			.UntilAsync(() => Volatile.Read(ref attempts) == 2, TestPolling.DefaultTimeout, "The retry must run after the delay.")
			.ConfigureAwait(false);

		fixture.Runner.Cancel(document.DocumentUri);
		await run.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunAsync_WhenARetrySettles_StopsRetrying()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		int attempts = 0;

		Task run = fixture.Runner.RunAsync(document, _ => Task.FromResult(Interlocked.Increment(ref attempts) == 2), CancellationToken.None);

		await fixture.AdvanceThroughRetryWaitAsync(0).ConfigureAwait(false);
		await run.ConfigureAwait(false);

		Assert.AreEqual(2, Volatile.Read(ref attempts));
		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheDocumentChangesBeforeTheRetry_DoesNotRetry()
	{
		var fixture = new TestHost();
		MirroredDocumentSnapshot document = fixture.Open("a.lua");

		int attempts = 0;

		Task run = fixture.Runner.RunAsync(
			document,

			_ =>
			{
				Interlocked.Increment(ref attempts);

				// The change advances the tracked version, so the request was for older text and the change brings its own request.
				fixture.Documents.Synchronize(document.DocumentUri.LocalPath!, "changed content", leases: DocumentLeaseKinds.None);
				return Task.FromResult(false);
			},

			CancellationToken.None
		);

		await fixture.AdvanceThroughRetryWaitAsync(0).ConfigureAwait(false);
		await run.ConfigureAwait(false);

		Assert.AreEqual(1, Volatile.Read(ref attempts));
		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_RunsTheRequestForEveryOpenDocument()
	{
		var fixture = new TestHost();

		fixture.Open("a.lua");
		fixture.Open("b.lua");
		fixture.Open("c.lua");

		List<string> visited = [];

		await fixture
			.Runner.RunForOpenDocumentsAsync(
				(document, _) =>
				{
					lock (visited)
						visited.Add(Path.GetFileName(document.DocumentUri.LocalPath!));

					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["a.lua", "b.lua", "c.lua"], visited, SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_RunsNoMoreThanTheBoundAtOnce()
	{
		var fixture = new TestHost(maxConcurrentRequests: 2);

		for (int i = 0; i < 5; i++)
			fixture.Open($"doc{i}.lua");

		int running = 0;
		int highWater = 0;
		int started = 0;

		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task fanOut = fixture.Runner.RunForOpenDocumentsAsync(
			async (_, _) =>
			{
				int now = Interlocked.Increment(ref running);

				InterlockedMax(ref highWater, now);
				Interlocked.Increment(ref started);

				await release.Task.ConfigureAwait(false);

				Interlocked.Decrement(ref running);
			},

			CancellationToken.None
		);

		await TestPolling
			.UntilAsync(() => Volatile.Read(ref started) == 2, TestPolling.DefaultTimeout, "The bound must admit two requests.")
			.ConfigureAwait(false);

		// The two admitted requests are parked on the gate and the coordinator raises no signal for a third one that stays waiting, so only
		// the window can show that none is admitted.
		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreEqual(2, Volatile.Read(ref started));

		release.SetResult();
		await fanOut.ConfigureAwait(false);

		Assert.AreEqual(5, Volatile.Read(ref started));
		Assert.AreEqual(2, Volatile.Read(ref highWater));
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_SkipsADocumentThatClosedWhileItWaitedForTheBound()
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("a.lua");
		fixture.Open("b.lua");

		List<string> visited = [];

		var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task fanOut = fixture.Runner.RunForOpenDocumentsAsync(
			async (document, _) =>
			{
				lock (visited)
					visited.Add(Path.GetFileName(document.DocumentUri.LocalPath!));

				firstStarted.TrySetResult();
				await release.Task.ConfigureAwait(false);
			},

			CancellationToken.None
		);

		await firstStarted.Task.ConfigureAwait(false);

		string waitingPath = TestPaths.Script(visited[0] == "a.lua" ? "b.lua" : "a.lua");

		fixture.Documents.Close(waitingPath);
		release.SetResult();

		await fanOut.ConfigureAwait(false);

		Assert.HasCount(1, visited);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_GivesEachFanOutItsOwnBound()
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("a.lua");

		int started = 0;

		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task Request(MirroredDocumentSnapshot document, CancellationToken token)
		{
			Interlocked.Increment(ref started);
			return release.Task;
		}

		Task firstFanOut = fixture.Runner.RunForOpenDocumentsAsync(Request, CancellationToken.None);
		Task secondFanOut = fixture.Runner.RunForOpenDocumentsAsync(Request, CancellationToken.None);

		await TestPolling
			.UntilAsync(() => Volatile.Read(ref started) == 2, TestPolling.DefaultTimeout, "Two fan-outs must not share one bound.")
			.ConfigureAwait(false);

		release.SetResult();
		await Task.WhenAll(firstFanOut, secondFanOut).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_StartsTheRequestsInPathOrder()
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("c.lua");
		fixture.Open("a.lua");
		fixture.Open("b.lua");

		List<string> visited = [];

		await fixture
			.Runner.RunForOpenDocumentsAsync(
				(document, _) =>
				{
					lock (visited)
						visited.Add(Path.GetFileName(document.DocumentUri.LocalPath!));

					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["a.lua", "b.lua", "c.lua"], visited);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WithNoOpenDocuments_CompletesEvenForACanceledToken()
	{
		var fixture = new TestHost();

		using var caller = new CancellationTokenSource();

		await caller.CancelAsync().ConfigureAwait(false);

		await fixture.Runner.RunForOpenDocumentsAsync((_, _) => Task.CompletedTask, caller.Token).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WithACanceledToken_StartsNoRequestAndIsCanceled()
	{
		var fixture = new TestHost();

		fixture.Open("a.lua");
		fixture.Open("b.lua");

		using var caller = new CancellationTokenSource();

		await caller.CancelAsync().ConfigureAwait(false);

		int started = 0;

		await Assert
			.ThrowsAsync<OperationCanceledException>(() =>
				fixture.Runner.RunForOpenDocumentsAsync(
					(_, _) =>
					{
						Interlocked.Increment(ref started);
						return Task.CompletedTask;
					},

					caller.Token
				)
			)
			.ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref started));
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WhenTheCallerCancels_EndsCanceledAndEveryRequestSawTheCallersToken()
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("a.lua");
		fixture.Open("b.lua");
		fixture.Open("c.lua");

		using var caller = new CancellationTokenSource();

		List<CancellationToken> tokens = [];

		var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task fanOut = fixture.Runner.RunForOpenDocumentsAsync(
			async (_, token) =>
			{
				lock (tokens)
					tokens.Add(token);

				firstStarted.TrySetResult();
				await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
			},

			caller.Token
		);

		await firstStarted.Task.ConfigureAwait(false);
		await caller.CancelAsync().ConfigureAwait(false);

		// A request that waits for the bound may or may not start once the token is canceled; the fan-out ends canceled either way.
		await Assert.ThrowsAsync<OperationCanceledException>(() => fanOut).ConfigureAwait(false);

		lock (tokens)
			Assert.IsTrue(tokens.TrueForAll(token => token == caller.Token));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task RunForOpenDocumentsAsync_WhenARequestFaults_RunsEveryOtherDocumentAndRethrowsTheFault(bool faultsSynchronously)
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("a.lua");
		fixture.Open("b.lua");
		fixture.Open("c.lua");

		using var caller = new CancellationTokenSource();

		var failure = new InvalidOperationException("b failed");

		List<string> visited = [];
		List<CancellationToken> tokens = [];

		InvalidOperationException thrown = await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() =>
				fixture.Runner.RunForOpenDocumentsAsync(
					(document, token) =>
					{
						string fileName = Path.GetFileName(document.DocumentUri.LocalPath!);

						lock (visited)
						{
							visited.Add(fileName);
							tokens.Add(token);
						}

						if (fileName != "b.lua")
							return Task.CompletedTask;

						return faultsSynchronously ? throw failure : Task.FromException(failure);
					},

					caller.Token
				)
			)
			.ConfigureAwait(false);

		Assert.AreSame(failure, thrown);
		Assert.AreSequenceEqual(["a.lua", "b.lua", "c.lua"], visited);
		Assert.IsTrue(tokens.TrueForAll(token => token == caller.Token), "Each request receives the caller's token.");
		Assert.IsFalse(caller.IsCancellationRequested);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WhenARequestFaults_LeavesTheRunningRequestsAloneUntilTheySettle()
	{
		var fixture = new TestHost(maxConcurrentRequests: 3);

		fixture.Open("a.lua");
		fixture.Open("b.lua");
		fixture.Open("c.lua");

		using var caller = new CancellationTokenSource();

		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		List<CancellationToken> runningTokens = [];
		int started = 0;

		Task fanOut = fixture.Runner.RunForOpenDocumentsAsync(
			async (document, token) =>
			{
				Interlocked.Increment(ref started);

				if (Path.GetFileName(document.DocumentUri.LocalPath!) == "b.lua")
					throw new InvalidOperationException("b failed");

				lock (runningTokens)
					runningTokens.Add(token);

				await release.Task.ConfigureAwait(false);
			},

			caller.Token
		);

		await TestPolling
			.UntilAsync(() => Volatile.Read(ref started) == 3, TestPolling.DefaultTimeout, "All three requests must start.")
			.ConfigureAwait(false);

		// The second request has failed while the other two still run: the fan-out waits for them, and their tokens stay live.
		Assert.IsFalse(fanOut.IsCompleted);

		lock (runningTokens)
			Assert.IsTrue(runningTokens.TrueForAll(token => token == caller.Token && !token.IsCancellationRequested));

		release.SetResult();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => fanOut).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WhenSeveralRequestsFault_RunsEveryDocumentAndRethrowsOneOfTheFaults()
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("a.lua");
		fixture.Open("b.lua");
		fixture.Open("c.lua");

		var firstFailure = new InvalidOperationException("a failed");
		var secondFailure = new InvalidOperationException("b failed");

		List<string> visited = [];

		InvalidOperationException thrown = await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() =>
				fixture.Runner.RunForOpenDocumentsAsync(
					(document, _) =>
					{
						string fileName = Path.GetFileName(document.DocumentUri.LocalPath!);

						lock (visited)
							visited.Add(fileName);

						return fileName switch
						{
							"a.lua" => throw firstFailure,
							"b.lua" => throw secondFailure,
							_ => Task.CompletedTask,
						};
					},

					CancellationToken.None
				)
			)
			.ConfigureAwait(false);

		Assert.IsTrue(ReferenceEquals(thrown, firstFailure) || ReferenceEquals(thrown, secondFailure));
		Assert.AreSequenceEqual(["a.lua", "b.lua", "c.lua"], visited);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WhenOneRequestIsCanceledAndAnotherFaults_RethrowsTheFault()
	{
		var fixture = new TestHost(maxConcurrentRequests: 4);

		fixture.Open("a.lua");
		fixture.Open("b.lua");

		InvalidOperationException thrown = await Assert
			.ThrowsExactlyAsync<InvalidOperationException>(() =>
				fixture.Runner.RunForOpenDocumentsAsync(
					(document, _) =>
					{
						if (Path.GetFileName(document.DocumentUri.LocalPath!) == "a.lua")
							throw new OperationCanceledException();

						throw new InvalidOperationException("b failed");
					},

					CancellationToken.None
				)
			)
			.ConfigureAwait(false);

		Assert.AreEqual("b failed", thrown.Message);
	}

	[TestMethod]
	public async Task RunForOpenDocumentsAsync_WhenARequestIsCanceledOnItsOwn_RunsTheOtherDocumentsAndIsCanceled()
	{
		var fixture = new TestHost(maxConcurrentRequests: 1);

		fixture.Open("a.lua");
		fixture.Open("b.lua");

		List<string> visited = [];

		await Assert
			.ThrowsAsync<OperationCanceledException>(() =>
				fixture.Runner.RunForOpenDocumentsAsync(
					(document, _) =>
					{
						string fileName = Path.GetFileName(document.DocumentUri.LocalPath!);

						lock (visited)
							visited.Add(fileName);

						return fileName == "a.lua" ? throw new OperationCanceledException() : Task.CompletedTask;
					},

					CancellationToken.None
				)
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["a.lua", "b.lua"], visited);
	}

	private static void InterlockedMax(ref int location, int value)
	{
		int current = Volatile.Read(ref location);

		while (value > current)
		{
			int observed = Interlocked.CompareExchange(ref location, value, current);

			if (observed == current)
				return;

			current = observed;
		}
	}
}
