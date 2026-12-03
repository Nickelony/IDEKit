using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Pins how one request attempt settles, without the retry decision of the runner that owns it.</summary>
[TestClass]
public sealed class RequestAttemptRunnerTests
{
	private const long Generation = 7;
	private const string Method = "textDocument/hover";

	private static RequestAttemptRunner CreateRunner(
		ProviderLifetime? disposal = null,
		RequestTimeoutCounter? timeouts = null,
		TimeSpan? requestTimeout = null,
		ILogger? logger = null,
		TimeProvider? timeProvider = null
	)
	{
		return new(
			workspaceRootFolderPathsDisplayText: TestPaths.Root,
			requestTimeout: requestTimeout ?? TimeSpan.FromSeconds(30),
			disposal: disposal ?? new ProviderLifetime(),
			timeouts: timeouts ?? new RequestTimeoutCounter(restartThreshold: 2),
			logger: logger ?? NullLogger.Instance,
			timeProvider: timeProvider ?? TimeProvider.System
		);
	}

	private static Task<RequestAttemptResult<string>> AttemptAsync(
		RequestAttemptRunner runner,
		FakeLanguageServerClient client,
		bool isRetry = false,
		RequestSendPolicy policy = RequestSendPolicy.Repeatable,
		CancellationToken cancellationToken = default
	)
	{
		return runner.SendAsync(
			client,
			request: TestRequests.Untyped<string>(Method, new object()),
			connectionGeneration: Generation,
			isRetry,
			policy,
			cancellationToken
		);
	}

	private static RequestSendPolicy PolicyOf(bool once) => once ? RequestSendPolicy.Once : RequestSendPolicy.Repeatable;

	private static FakeLanguageServerClient ClientThatThrows(Exception exception) =>
		new() { ConnectionGeneration = Generation, SendRequestHandler = (_, _, _) => throw exception };

	private static Exception CreateFailure(Type failure)
	{
		if (failure == typeof(LanguageServerResponseErrorException))
			return new LanguageServerResponseErrorException(-32603, "Rejected.", null);

		return (Exception)Activator.CreateInstance(failure)!;
	}

	private static async Task<object?> DelayUntilCanceledAsync(CancellationToken cancellationToken)
	{
		await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		return null;
	}

	private static RequestTimeoutCounter CounterWithOneTimeout()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 5);
		_ = timeouts.RecordTimeout(Generation, startedTimestamp: 0, timedOutTimestamp: 0);

		return timeouts;
	}

	[TestMethod]
	public async Task SendAsync_WhenTheServerAnswers_SucceedsAndClearsTheTimeoutStreakOfThatGeneration()
	{
		RequestTimeoutCounter timeouts = CounterWithOneTimeout();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SendRequestHandler = (_, _, _) => Task.FromResult<object?>("response"),
		};

		RequestAttemptResult<string> result = await AttemptAsync(CreateRunner(timeouts: timeouts), client).ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.Succeeded, result.Outcome);
		Assert.AreEqual("response", result.Response);
		Assert.AreEqual(0, timeouts.ConsecutiveTimeouts);
		Assert.AreEqual(Generation, timeouts.TrackedGeneration);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheCallerCancelsAsTheResponseArrives_ThrowsInsteadOfSucceeding()
	{
		using var cancellation = new CancellationTokenSource();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, _) =>
			{
				cancellation.Cancel();
				return Task.FromResult<object?>("response");
			},
		};

		await Assert
			.ThrowsExactlyAsync<OperationCanceledException>(() => AttemptAsync(CreateRunner(), client, cancellationToken: cancellation.Token))
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheCallerCancelsDuringTheRequest_RethrowsAndCountsNoTimeout()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using var cancellation = new CancellationTokenSource();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, token) =>
			{
				started.TrySetResult();
				return DelayUntilCanceledAsync(token);
			},
		};

		Task<RequestAttemptResult<string>> attempt = AttemptAsync(CreateRunner(timeouts: timeouts), client, cancellationToken: cancellation.Token);

		await started.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => attempt).ConfigureAwait(false);
		Assert.AreEqual(0, timeouts.ConsecutiveTimeouts);
		Assert.IsEmpty(client.MarkedUnhealthyGenerations);
	}

	[TestMethod]
	public async Task SendAsync_WhenARepeatableRequestTimesOut_FallsBackAndCountsOneTimeoutOnItsGeneration()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 3);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		RequestAttemptResult<string> result = await AttemptAsync(
				CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(30)),
				client
			)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.TimedOut, result.Outcome);
		Assert.IsNull(result.Response);
		Assert.AreEqual(1, timeouts.ConsecutiveTimeouts);
		Assert.AreEqual(Generation, timeouts.TrackedGeneration);
		Assert.IsEmpty(client.MarkedUnhealthyGenerations);
	}

	[TestMethod]
	public async Task SendAsync_WhenTimeoutsReachTheThreshold_MarksTheGenerationUnhealthyOnce()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 2);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		RequestAttemptRunner runner = CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(20));

		for (int attempt = 0; attempt < 3; attempt++)
			await AttemptAsync(runner, client).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreSequenceEqual([Generation], [.. client.MarkedUnhealthyGenerations]);
		Assert.AreEqual(3, timeouts.ConsecutiveTimeouts);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheTimeoutRestartEndsTheSession_RecordsTheRestartRequestBeforeAStartCanSettle()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		// A start that settles as soon as the mark ends the session takes the request at that moment, as the lifecycle coordinator does.
		bool settlingStartFoundTheRequest = false;

		client.ConnectionUnavailable += (_, _) => settlingStartFoundTheRequest = timeouts.TryTakeRestartRequest();

		await AttemptAsync(CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(20)), client)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(
			settlingStartFoundTheRequest,
			"The restart request was recorded after the session ended, so a start that settled in between exempted nothing."
		);

		Assert.IsFalse(timeouts.TryTakeRestartRequest(), "The start took the request.");
	}

	[TestMethod]
	public async Task SendAsync_WhenTheClientDeclinesTheUnhealthyMark_LeavesNoRestartRequestBehind()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			TryMarkConnectionUnhealthyResult = false,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		await AttemptAsync(CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(20)), client)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(timeouts.TryTakeRestartRequest(), "No session was ended, so a later crash must not be exempt from the restart limit.");
	}

	[TestMethod]
	public async Task SendAsync_WhenTheUnhealthyMarkThrows_LeavesNoRestartRequestBehind()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			ThrowOnTryMarkConnectionUnhealthy = true,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		await Assert
			.ThrowsAsync<InvalidOperationException>(() =>
				AttemptAsync(CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(20)), client)
			)
			.ConfigureAwait(false);

		Assert.IsFalse(timeouts.TryTakeRestartRequest());
	}

	[TestMethod]
	public async Task SendAsync_WhenTheTimeoutIsRecordedLate_CountsARequestThatStartedAfterTheTimeoutFired()
	{
		var time = new FakeTimeProvider();
		var timeouts = new RequestTimeoutCounter(restartThreshold: 5);
		var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		int started = 0;
		int canceled = 0;

		// A canceled attempt holds its handler until the test releases it, so the timeout is recorded long after it fired.
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = async (_, _, token) =>
			{
				TaskCompletionSource release = Interlocked.Increment(ref started) == 1 ? releaseFirst : releaseSecond;

				try
				{
					return await DelayUntilCanceledAsync(token).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					Interlocked.Increment(ref canceled);
					await release.Task.ConfigureAwait(false);

					throw;
				}
			},
		};

		RequestAttemptRunner runner = CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromSeconds(10), timeProvider: time);

		Task<RequestAttemptResult<string>> first = AttemptAsync(runner, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref started) == 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		time.Advance(TimeSpan.FromSeconds(10));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref canceled) == 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// The second request starts a second after the first timeout fired, and the first timeout is recorded a second after that.
		time.Advance(TimeSpan.FromSeconds(1));
		Task<RequestAttemptResult<string>> second = AttemptAsync(runner, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref started) == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		time.Advance(TimeSpan.FromSeconds(1));
		releaseFirst.SetResult();

		Assert.AreEqual(
			RequestAttemptOutcome.TimedOut,
			(await first.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false)).Outcome
		);

		Assert.AreEqual(1, timeouts.ConsecutiveTimeouts);

		time.Advance(TimeSpan.FromSeconds(10));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref canceled) == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));
		releaseSecond.SetResult();

		Assert.AreEqual(
			RequestAttemptOutcome.TimedOut,
			(await second.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false)).Outcome
		);

		Assert.AreEqual(2, timeouts.ConsecutiveTimeouts, "The second request did not wait during the first timeout, so it counts.");
	}

	[TestMethod]
	public async Task SendAsync_WhenTheTimerFiresBeforeTheDueMoment_CountsARequestThatStartedRightAfterwards()
	{
		var time = new FakeTimeProvider();
		var clock = new LaggingClockProvider(time);
		var timeouts = new RequestTimeoutCounter(restartThreshold: 5);

		int started = 0;

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, token) =>
			{
				_ = Interlocked.Increment(ref started);
				return DelayUntilCanceledAsync(token);
			},
		};

		RequestAttemptRunner runner = CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromSeconds(10), timeProvider: clock);

		// The timer fires a millisecond before the due moment that the clock reads, as a coarse system timer does.
		Task<RequestAttemptResult<string>> first = AttemptAsync(runner, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref started) == 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		clock.Lag = TimeSpan.FromMilliseconds(1.0);
		time.Advance(TimeSpan.FromSeconds(10));

		_ = await first.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task<RequestAttemptResult<string>> second = AttemptAsync(runner, client);
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref started) == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		time.Advance(TimeSpan.FromSeconds(10));

		_ = await second.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, timeouts.ConsecutiveTimeouts, "The second request did not wait during the first timeout, so it counts.");
	}

	[TestMethod]
	public async Task SendAsync_WhenTheClientDeclinesTheUnhealthyMark_StillFallsBackAndLogsAtDebug()
	{
		using var logger = new RecordingLogger();
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			TryMarkConnectionUnhealthyResult = false,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		RequestAttemptResult<string> result = await AttemptAsync(
				CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(20), logger: logger),
				client
			)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.TimedOut, result.Outcome);
		Assert.AreSequenceEqual([Generation], [.. client.MarkedUnhealthyGenerations]);
		Assert.AreEqual(LogLevel.Debug, logger.Entries.Single().Level);
	}

	[TestMethod]
	public async Task SendAsync_WithRestartsDisabled_NeverMarksTheGenerationUnhealthy()
	{
		var timeouts = new RequestTimeoutCounter(restartThreshold: 0);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,
			SendRequestHandler = (_, _, token) => DelayUntilCanceledAsync(token),
		};

		RequestAttemptRunner runner = CreateRunner(timeouts: timeouts, requestTimeout: TimeSpan.FromMilliseconds(20));

		for (int attempt = 0; attempt < 3; attempt++)
			await AttemptAsync(runner, client).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(client.MarkedUnhealthyGenerations);
	}

	[TestMethod]
	[DataRow(false, true)]
	[DataRow(true, false)]
	public async Task SendAsync_OnceTheRequestTimeoutElapsed_CancelsTheTokenOfARepeatableRequestOnly(bool once, bool expectedCanceled)
	{
		bool observedCanceled = false;

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = async (_, _, token) =>
			{
				// The handler ignores the token and outlasts the timeout, so what it reads afterwards is the policy's doing. A repeatable request
				// is released the moment its timeout cancels the token; a request sent once has no timeout, so it waits out a fixed span.
				var timedOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

				using CancellationTokenRegistration registration = token.Register(() => timedOut.TrySetResult());

				await Task.WhenAny(timedOut.Task, Task.Delay(once ? TimeSpan.FromMilliseconds(100) : TestPolling.DefaultTimeout, token))
					.ConfigureAwait(false);

				observedCanceled = token.IsCancellationRequested;

				return "late";
			},
		};

		await AttemptAsync(CreateRunner(requestTimeout: TimeSpan.FromMilliseconds(20)), client, policy: PolicyOf(once)).ConfigureAwait(false);

		Assert.AreEqual(expectedCanceled, observedCanceled);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task SendAsync_WhenTheProviderIsDisposedDuringTheRequest_FallsBackAndCountsNoTimeout(bool once)
	{
		var disposal = new ProviderLifetime();
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, token) =>
			{
				started.TrySetResult();
				return DelayUntilCanceledAsync(token);
			},
		};

		Task<RequestAttemptResult<string>> attempt = AttemptAsync(CreateRunner(disposal, timeouts), client, policy: PolicyOf(once));

		await started.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		disposal.Signal();

		RequestAttemptResult<string> result = await attempt
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.Fallback, result.Outcome);
		Assert.AreEqual(0, timeouts.ConsecutiveTimeouts);
		Assert.IsEmpty(client.MarkedUnhealthyGenerations);
	}

	[TestMethod]
	public async Task SendAsync_WhenAnUnownedSourceCancelsTheRequest_FallsBackWithoutCountingATimeout()
	{
		using var logger = new RecordingLogger();
		var timeouts = new RequestTimeoutCounter(restartThreshold: 1);

		using FakeLanguageServerClient client = ClientThatThrows(new OperationCanceledException());

		RequestAttemptResult<string> result = await AttemptAsync(CreateRunner(timeouts: timeouts, logger: logger), client).ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.Fallback, result.Outcome);
		Assert.AreEqual(0, timeouts.ConsecutiveTimeouts);
		Assert.IsEmpty(client.MarkedUnhealthyGenerations);
		Assert.AreEqual(LogLevel.Debug, logger.Entries.Single().Level);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheClientIsDisposedWhileTheProviderDisposes_FallsBackSilently()
	{
		using var logger = new RecordingLogger();
		var disposal = new ProviderLifetime();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, _) =>
			{
				disposal.Signal();
				throw new ObjectDisposedException(nameof(FakeLanguageServerClient));
			},
		};

		RequestAttemptResult<string> result = await AttemptAsync(CreateRunner(disposal, logger: logger), client).ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.Fallback, result.Outcome);
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheClientIsDisposedWhileTheProviderIsLive_PropagatesTheException()
	{
		using FakeLanguageServerClient client = ClientThatThrows(new ObjectDisposedException(nameof(FakeLanguageServerClient)));
		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => AttemptAsync(CreateRunner(), client)).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheCallerCanceledAsTheProviderDisposes_ThrowsInsteadOfFallingBack()
	{
		var disposal = new ProviderLifetime();
		using var cancellation = new CancellationTokenSource();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, _) =>
			{
				disposal.Signal();
				cancellation.Cancel();

				throw new ObjectDisposedException(nameof(FakeLanguageServerClient));
			},
		};

		await Assert
			.ThrowsExactlyAsync<OperationCanceledException>(() => AttemptAsync(CreateRunner(disposal), client, cancellationToken: cancellation.Token))
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheResponseCannotBeProcessed_FallsBackLogsAWarningAndClearsTheTimeoutStreak()
	{
		using var logger = new RecordingLogger();
		RequestTimeoutCounter timeouts = CounterWithOneTimeout();

		using FakeLanguageServerClient client = ClientThatThrows(new JsonException("The payload is not a response."));

		RequestAttemptResult<string> result = await AttemptAsync(CreateRunner(timeouts: timeouts, logger: logger), client).ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.Fallback, result.Outcome);
		Assert.AreEqual(0, timeouts.ConsecutiveTimeouts);

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.AreEqual("The payload is not a response.", entry.ExceptionMessage);
	}

	[TestMethod]
	[DataRow(typeof(JsonException))]
	[DataRow(typeof(LanguageServerResponseErrorException))]
	public async Task SendAsync_WhenTheCallerCanceledBeforeTheFailureSurfaced_ThrowsAndKeepsTheTimeoutStreak(Type failure)
	{
		RequestTimeoutCounter timeouts = CounterWithOneTimeout();
		using var cancellation = new CancellationTokenSource();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, _) =>
			{
				cancellation.Cancel();
				throw CreateFailure(failure);
			},
		};

		await Assert
			.ThrowsExactlyAsync<OperationCanceledException>(() =>
				AttemptAsync(CreateRunner(timeouts: timeouts), client, cancellationToken: cancellation.Token)
			)
			.ConfigureAwait(false);

		Assert.AreEqual(1, timeouts.ConsecutiveTimeouts);
	}

	[TestMethod]
	[DataRow(-32601, LogLevel.Debug)]
	[DataRow(-32801, LogLevel.Debug)]
	[DataRow(-32800, LogLevel.Debug)]
	[DataRow(-32602, LogLevel.Warning)]
	[DataRow(-32603, LogLevel.Warning)]
	public async Task SendAsync_WhenTheServerRejectsTheRequest_FallsBackLogsByCodeAndClearsTheTimeoutStreak(int errorCode, LogLevel expectedLevel)
	{
		using var logger = new RecordingLogger();
		RequestTimeoutCounter timeouts = CounterWithOneTimeout();

		using FakeLanguageServerClient client = ClientThatThrows(new LanguageServerResponseErrorException(errorCode, "Rejected.", null));

		RequestAttemptResult<string> result = await AttemptAsync(CreateRunner(timeouts: timeouts, logger: logger), client).ConfigureAwait(false);

		Assert.AreEqual(RequestAttemptOutcome.Fallback, result.Outcome);
		Assert.AreEqual(0, timeouts.ConsecutiveTimeouts);
		Assert.AreEqual(expectedLevel, logger.Entries.Single().Level);
	}

	[TestMethod]
	[DataRow(typeof(LanguageServerConnectionUnavailableException), false, false, nameof(RequestAttemptOutcome.RetryConnection))]
	[DataRow(typeof(LanguageServerConnectionUnavailableException), true, false, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(LanguageServerConnectionUnavailableException), false, true, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(LanguageServerConnectionUnavailableException), true, true, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(LanguageServerConnectionSupersededException), false, false, nameof(RequestAttemptOutcome.RetryConnection))]
	[DataRow(typeof(LanguageServerConnectionSupersededException), true, false, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(LanguageServerConnectionSupersededException), false, true, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(LanguageServerConnectionSupersededException), true, true, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(IOException), false, false, nameof(RequestAttemptOutcome.RetryConnection))]
	[DataRow(typeof(IOException), true, false, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(IOException), false, true, nameof(RequestAttemptOutcome.Fallback))]
	[DataRow(typeof(IOException), true, true, nameof(RequestAttemptOutcome.Fallback))]
	public async Task SendAsync_AtAConnectionBoundary_RetriesOnlyTheFirstAttemptOfARepeatableRequest(
		Type boundary,
		bool isRetry,
		bool once,
		string expectedOutcome
	)
	{
		RequestTimeoutCounter timeouts = CounterWithOneTimeout();

		using FakeLanguageServerClient client = ClientThatThrows(CreateFailure(boundary));

		RequestAttemptResult<string> result = await AttemptAsync(runner: CreateRunner(timeouts: timeouts), client, isRetry, policy: PolicyOf(once))
			.ConfigureAwait(false);

		Assert.AreEqual(expectedOutcome, result.Outcome.ToString());
		Assert.IsNull(result.Response);

		// A boundary neither proves the connection responsive nor counts as a timeout, so the streak stays as it was.
		Assert.AreEqual(1, timeouts.ConsecutiveTimeouts);
	}

	[TestMethod]
	[DataRow(false, false, LogLevel.Debug)]
	[DataRow(true, false, LogLevel.Debug)]
	[DataRow(false, true, LogLevel.Warning)]
	public async Task SendAsync_AtAConnectionBoundary_LogsAWarningOnlyForARequestThatIsNotSentAgain(bool isRetry, bool once, LogLevel expectedLevel)
	{
		using var logger = new RecordingLogger();
		using FakeLanguageServerClient client = ClientThatThrows(new LanguageServerConnectionUnavailableException());

		await AttemptAsync(runner: CreateRunner(logger: logger), client, isRetry, policy: PolicyOf(once)).ConfigureAwait(false);

		Assert.AreEqual(expectedLevel, logger.Entries.Single().Level);
	}

	[TestMethod]
	public async Task SendAsync_WhenTheCallerCanceledBeforeAConnectionBoundarySurfaced_Throws()
	{
		using var cancellation = new CancellationTokenSource();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = Generation,

			SendRequestHandler = (_, _, _) =>
			{
				cancellation.Cancel();
				throw new LanguageServerConnectionSupersededException();
			},
		};

		await Assert
			.ThrowsExactlyAsync<OperationCanceledException>(() => AttemptAsync(CreateRunner(), client, cancellationToken: cancellation.Token))
			.ConfigureAwait(false);
	}

	// Reads the clock of another provider a little behind its timers, so a timer can fire before the due moment that the clock shows.
	private sealed class LaggingClockProvider(FakeTimeProvider inner) : TimeProvider
	{
		public TimeSpan Lag { get; set; }
		public override long TimestampFrequency => inner.TimestampFrequency;

		public override long GetTimestamp() => inner.GetTimestamp() - (long)(Lag.TotalSeconds * inner.TimestampFrequency);
		public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
			inner.CreateTimer(callback, state, dueTime, period);
	}

	public required TestContext TestContext { get; set; }
}
