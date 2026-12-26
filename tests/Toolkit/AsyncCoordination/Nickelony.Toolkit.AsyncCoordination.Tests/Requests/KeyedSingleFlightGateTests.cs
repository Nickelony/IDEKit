namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Covers the single-flight gate: one run of the work for concurrent callers, and the cancellation of the callers.
/// </summary>
[TestClass]
public sealed class KeyedSingleFlightGateTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task RunAsync_FromConcurrentCallersOfOneKey_RunsTheWorkOnceAndSharesTheResult()
	{
		var gate = new KeyedSingleFlightGate<string, int>();
		var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

		int runs = 0;

		Task<int> Work(CancellationToken _)
		{
			Interlocked.Increment(ref runs);
			return release.Task;
		}

		Task<int> first = gate.RunAsync("a", Work, Token);
		Task<int> second = gate.RunAsync("a", Work, Token);
		Task<int> third = gate.RunAsync("a", Work, Token);

		release.SetResult(42);

		Assert.AreSequenceEqual([42, 42, 42], await Task.WhenAll(first, second, third));
		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public async Task RunAsync_ForDifferentKeys_RunsTheWorkOfEachKey()
	{
		var gate = new KeyedSingleFlightGate<string, string>();
		int runs = 0;

		Task<string> Work(CancellationToken _)
		{
			Interlocked.Increment(ref runs);
			return Task.FromResult("done");
		}

		await Task.WhenAll(gate.RunAsync("a", Work, Token), gate.RunAsync("b", Work, Token));

		Assert.AreEqual(2, runs);
	}

	[TestMethod]
	public async Task RunAsync_AfterTheWorkEnded_RunsItAgain()
	{
		var gate = new KeyedSingleFlightGate<string, int>();
		int runs = 0;

		Task<int> Work(CancellationToken _) => Task.FromResult(Interlocked.Increment(ref runs));

		Assert.AreEqual(1, await gate.RunAsync("a", Work, Token));
		Assert.AreEqual(2, await gate.RunAsync("a", Work, Token));
		Assert.IsFalse(gate.IsRunning("a"));
	}

	[TestMethod]
	public async Task RunAsync_UnderACaseInsensitiveComparer_SharesTheFlightOfKeysThatDifferByCase()
	{
		var gate = new KeyedSingleFlightGate<string, int>(StringComparer.OrdinalIgnoreCase);
		var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

		int runs = 0;

		Task<int> Work(CancellationToken _)
		{
			Interlocked.Increment(ref runs);
			return release.Task;
		}

		Task<int> first = gate.RunAsync("File", Work, Token);
		Task<int> second = gate.RunAsync("FILE", Work, Token);

		release.SetResult(1);
		await Task.WhenAll(first, second);

		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public async Task RunAsync_WhenOneCallerCancels_KeepsTheWorkRunningForTheOthers()
	{
		var gate = new KeyedSingleFlightGate<string, int>();
		var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

		CancellationToken workToken = default;

		Task<int> Work(CancellationToken token)
		{
			workToken = token;
			return release.Task;
		}

		using var leaving = new CancellationTokenSource();

		Task<int> stays = gate.RunAsync("a", Work, Token);
		Task<int> leaves = gate.RunAsync("a", Work, leaving.Token);

		await leaving.CancelAsync();
		await Assert.ThrowsAsync<OperationCanceledException>(() => leaves);

		Assert.IsFalse(workToken.IsCancellationRequested, "A caller that stops waiting must not cancel the work of the others.");
		Assert.IsTrue(gate.IsRunning("a"));

		release.SetResult(7);

		Assert.AreEqual(7, await stays);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task RunAsync_WhenACallbackOfTheCanceledWorkThrows_StillEndsAsCanceled(bool isReported)
	{
		List<Exception> faults = [];
		var gate = new KeyedSingleFlightGate<string, int>(reportFault: isReported ? faults.Add : null);

		Task<int> Work(CancellationToken token)
		{
			token.Register(() => throw new InvalidOperationException("The process is gone."));
			return new TaskCompletionSource<int>().Task;
		}

		using var only = new CancellationTokenSource();
		Task<int> canceled = gate.RunAsync("a", Work, only.Token);

		await only.CancelAsync();
		await Assert.ThrowsAsync<OperationCanceledException>(() => canceled);

		Assert.HasCount(isReported ? 1 : 0, faults);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheLastCallerCancels_CancelsTheWorkAndLetsTheNextCallerStartItAfresh()
	{
		var gate = new KeyedSingleFlightGate<string, int>();
		var firstWorkCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		int runs = 0;

		Task<int> Work(CancellationToken token)
		{
			if (Interlocked.Increment(ref runs) == 1)
			{
				token.Register(() => firstWorkCanceled.TrySetResult());
				return new TaskCompletionSource<int>().Task;
			}

			return Task.FromResult(99);
		}

		using var only = new CancellationTokenSource();
		Task<int> canceled = gate.RunAsync("a", Work, only.Token);

		await only.CancelAsync();
		await Assert.ThrowsAsync<OperationCanceledException>(() => canceled);
		await firstWorkCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);

		Assert.IsFalse(gate.IsRunning("a"));
		Assert.AreEqual(99, await gate.RunAsync("a", Work, Token));
		Assert.AreEqual(2, runs);
	}

	[TestMethod]
	public async Task RunAsync_WhenTheWorkFaults_ReachesEveryCallerAndTheNextCallStartsAgain()
	{
		var gate = new KeyedSingleFlightGate<string, int>();
		var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

		int runs = 0;

		Task<int> Work(CancellationToken _) => Interlocked.Increment(ref runs) == 1 ? release.Task : Task.FromResult(5);

		Task<int> first = gate.RunAsync("a", Work, Token);
		Task<int> second = gate.RunAsync("a", Work, Token);

		release.SetException(new InvalidOperationException("failed"));

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first);
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => second);
		Assert.AreEqual(5, await gate.RunAsync("a", Work, Token));
	}

	[TestMethod]
	public async Task RunAsync_WhenTheWorkThrowsBeforeItReturnsATask_ReachesTheCaller()
	{
		var gate = new KeyedSingleFlightGate<string, int>();

		await Assert.ThrowsExactlyAsync<FormatException>(() => gate.RunAsync("a", _ => throw new FormatException("bad"), Token));

		Assert.IsFalse(gate.IsRunning("a"));
	}

	[TestMethod]
	public async Task RunAsync_WithATokenCanceledBeforeTheCall_StartsNothing()
	{
		var gate = new KeyedSingleFlightGate<string, int>();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();
		int runs = 0;

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			gate.RunAsync(
				"a",

				_ =>
				{
					runs++;
					return Task.FromResult(1);
				},

				canceled.Token
			)
		);

		Assert.AreEqual(0, runs);
	}

	[TestMethod]
	public async Task RunAsync_FromManyThreadsAtOnce_RunsTheWorkOnceForTheFlight()
	{
		var gate = new KeyedSingleFlightGate<int, int>();
		var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

		int runs = 0;

		Task<int> Work(CancellationToken _)
		{
			Interlocked.Increment(ref runs);
			return release.Task;
		}

		Task<int>[] callers = [.. Enumerable.Range(0, 64).Select(_ => Task.Run(() => gate.RunAsync(1, Work, Token), Token))];

		await TestPolling.UntilAsync(() => Volatile.Read(ref runs) == 1 && callers.All(caller => !caller.IsCompleted), TimeSpan.FromSeconds(5));
		await Task.Delay(100, Token);

		release.SetResult(3);

		Assert.IsTrue((await Task.WhenAll(callers)).All(result => result == 3));
		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public async Task RunAsync_WithoutTheKeyOrTheWork_Throws()
	{
		var gate = new KeyedSingleFlightGate<string, int>();

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => gate.RunAsync(null!, _ => Task.FromResult(1), Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => gate.RunAsync("a", null!, Token));
		Assert.ThrowsExactly<ArgumentNullException>(() => gate.IsRunning(null!));
	}
}
