namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers how the handshake and the host send the trace level without one level overtaking a newer one.
/// </summary>
[TestClass]
public sealed class ClientTraceStateTests
{
	[TestMethod]
	public async Task SendCurrentAsync_WhenTheHostSetsANewerLevelWhileAnEarlierSendRuns_SendsTheNewerLevelAfterIt()
	{
		var state = new ClientTraceState(TraceValue.Off);
		var sent = new List<TraceValue>();

		var firstSendStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirstSend = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		state.Value = TraceValue.Messages;

		// The handshake read the level that is current and is sending it when the host changes the level.
		Task handshakeSend = state.SendCurrentAsync(
			async level =>
			{
				firstSendStarted.SetResult();
				await releaseFirstSend.Task.ConfigureAwait(false);

				lock (sent)
					sent.Add(level);
			},

			heldLevel: TraceValue.Off,
			TestContext.CancellationToken
		);

		await firstSendStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		state.Value = TraceValue.Verbose;

		Task hostSend = state.SendCurrentAsync(
			level =>
			{
				lock (sent)
					sent.Add(level);

				return Task.CompletedTask;
			},

			heldLevel: null,
			TestContext.CancellationToken
		);

		Assert.IsFalse(hostSend.IsCompleted, "The host send waits for the send that runs.");

		releaseFirstSend.SetResult();

		await Task.WhenAll(handshakeSend, hostSend).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The server keeps the level it received last, and the older send had read its level before the newer one was set.
		Assert.AreSequenceEqual([TraceValue.Messages, TraceValue.Verbose], [.. sent]);
	}

	[TestMethod]
	public async Task SendCurrentAsync_ReadsTheLevelInsideTheGate_SoALevelSetWhileItWaitedIsTheOneSent()
	{
		var state = new ClientTraceState(TraceValue.Off);
		var sent = new List<TraceValue>();

		var firstSendStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirstSend = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		state.Value = TraceValue.Messages;

		Task first = state.SendCurrentAsync(
			async level =>
			{
				firstSendStarted.SetResult();
				await releaseFirstSend.Task.ConfigureAwait(false);

				lock (sent)
					sent.Add(level);
			},

			heldLevel: null,
			TestContext.CancellationToken
		);

		await firstSendStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The second caller queues behind the first, and the host sets a newer level before the second caller reads it.
		Task second = state.SendCurrentAsync(
			level =>
			{
				lock (sent)
					sent.Add(level);

				return Task.CompletedTask;
			},

			heldLevel: TraceValue.Off,
			TestContext.CancellationToken
		);

		state.Value = TraceValue.Verbose;
		releaseFirstSend.SetResult();

		await Task.WhenAll(first, second).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(TraceValue.Verbose, sent[^1], "The last send carries the newest level.");
	}

	[TestMethod]
	public async Task SendCurrentAsync_WhenTheCurrentLevelIsTheOneTheServerHolds_SendsNothing()
	{
		var state = new ClientTraceState(TraceValue.Messages);
		int sends = 0;

		await state
			.SendCurrentAsync(_ => Task.FromResult(++sends), heldLevel: TraceValue.Messages, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(0, sends);
	}

	[TestMethod]
	public async Task SendCurrentAsync_WhenTheGateIsHeldAndTheTokenIsCanceled_ThrowsWithoutSending()
	{
		var state = new ClientTraceState(TraceValue.Messages);
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task holder = state.SendCurrentAsync(
			async _ =>
			{
				started.SetResult();
				await release.Task.ConfigureAwait(false);
			},

			heldLevel: null,
			TestContext.CancellationToken
		);

		await started.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		using var cancellation = new CancellationTokenSource();

		Task waiter = state.SendCurrentAsync(
			_ => throw new InvalidOperationException("A canceled wait must not send."),
			heldLevel: null,
			cancellation.Token
		);

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => waiter).ConfigureAwait(false);

		release.SetResult();

		await holder.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
	}

	public required TestContext TestContext { get; set; }
}
