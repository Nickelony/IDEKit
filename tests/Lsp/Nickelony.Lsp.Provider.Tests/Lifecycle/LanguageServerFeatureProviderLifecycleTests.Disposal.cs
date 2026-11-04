using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class LanguageServerFeatureProviderLifecycleTests
{
	[TestMethod]
	public void Dispose_IsIdempotent_AndDisposesTheClientOnce()
	{
		var client = new FakeLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.Dispose();
		provider.Dispose();

		Assert.AreEqual(1, client.DisposeCallCount);
		Assert.AreEqual(LanguageServerFeatureProviderState.Disposed, provider.State);
		Assert.IsFalse(provider.IsAvailable);
	}

	[TestMethod]
	public void Dispose_DetachesEveryClientEvent()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		Assert.AreEqual(1, client.DiagnosticsPublishedSubscriberCount);
		Assert.AreEqual(1, client.SemanticTokensRefreshRequestedSubscriberCount);
		Assert.AreEqual(1, client.DiagnosticRefreshRequestedSubscriberCount);
		Assert.AreEqual(1, client.ConnectionUnavailableSubscriberCount);

		provider.Dispose();

		Assert.AreEqual(0, client.DiagnosticsPublishedSubscriberCount);
		Assert.AreEqual(0, client.SemanticTokensRefreshRequestedSubscriberCount);
		Assert.AreEqual(0, client.DiagnosticRefreshRequestedSubscriberCount);
		Assert.AreEqual(0, client.ConnectionUnavailableSubscriberCount);
	}

	[TestMethod]
	public void Dispose_TearsTheProviderDownBeforeItDisposesTheClient()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var observation = ClientDisposalObservation.Attach(provider, client);

		provider.Dispose();

		observation.AssertProviderWasTornDown();
	}

	[TestMethod]
	public async Task DisposeAsync_TearsTheProviderDownBeforeItDisposesTheClient()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var observation = ClientDisposalObservation.Attach(provider, client);

		await provider.DisposeAsync().ConfigureAwait(false);

		observation.AssertProviderWasTornDown();
	}

	[TestMethod]
	public void Dispose_WhenACancellationCallbackOnTheDisposalTokenThrows_StillTearsTheProviderDownBeforeItDisposesTheClient()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var observation = ClientDisposalObservation.Attach(provider, client);

		using CancellationTokenRegistration registration = provider.Composition.Disposal.Token.Register(() =>
			throw new InvalidOperationException("The cancellation callback failed.")
		);

		provider.Dispose();

		observation.AssertProviderWasTornDown();
	}

	[TestMethod]
	public async Task DisposeAsync_WhenACancellationCallbackOnTheDisposalTokenThrows_StillTearsTheProviderDownBeforeItDisposesTheClient()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var observation = ClientDisposalObservation.Attach(provider, client);

		using CancellationTokenRegistration registration = provider.Composition.Disposal.Token.Register(() =>
			throw new InvalidOperationException("The cancellation callback failed.")
		);

		await provider.DisposeAsync().ConfigureAwait(false);

		observation.AssertProviderWasTornDown();
	}

	[TestMethod]
	public void Dispose_WhenADetachFromTheClientThrows_LogsItAndStillRunsTheStepsAfterIt()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using var client = new FakeLanguageServerClient { IsReady = false, ThrowOnSemanticTokensRefreshRequestedRemoval = true };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client, logger: logger);

		provider.Dispose();

		Assert.AreEqual(LanguageServerFeatureProviderState.Disposed, provider.State);
		Assert.AreEqual(1, client.DisposeCallCount);

		// The throwing step is the second of the four detaches, so the first and the two after it show that each step has its own guard.
		Assert.AreEqual(0, client.DiagnosticsPublishedSubscriberCount);
		Assert.AreEqual(1, client.SemanticTokensRefreshRequestedSubscriberCount);
		Assert.AreEqual(0, client.DiagnosticRefreshRequestedSubscriberCount);
		Assert.AreEqual(0, client.ConnectionUnavailableSubscriberCount);

		Assert.Contains(message => message.Contains("semantic tokens refresh subscription", StringComparison.Ordinal), logger.Messages);
	}

	[TestMethod]
	public void Dispose_ReleasesTheEventSubscribersOfTheHost()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		WeakReference subscriber = Subscribe(provider);

		provider.Dispose();

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(subscriber.IsAlive, "A disposed provider must not keep a reference to a host handler.");

		// The provider stays reachable during the collection, so the assertion cannot pass because the whole object was collected.
		GC.KeepAlive(provider);
	}

	[TestMethod]
	public async Task Dispose_CancelsARequestInFlightInsteadOfWaitingForItsTimeout()
	{
		var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new FakeLanguageServerClient
		{
			IsReady = false,

			SendRequestHandler = async (_, _, cancellationToken) =>
			{
				requestStarted.TrySetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

				return null;
			},
		};

		var host = new LanguageServerFeatureProviderTestHost(
			[s_workspaceRoot],
			client,
			new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.FromMinutes(5), RequestTimeoutRestartThreshold = 1 }
		);

		LanguageServerFeatureProvider provider = host.Provider;

		Task<HoverInformation?> hover = host.GetHoverAtOffsetAsync(
			filePath: s_filePath,
			Content,
			offset: 0,
			cancellationToken: TestContext.CancellationToken
		);

		await requestStarted.Task.WaitAsync(s_waitTimeout).ConfigureAwait(false);

		provider.Dispose();

		// Disposal cancels the disposal token the request is linked to, so the request returns its fallback at once.
		Assert.IsNull(await hover.WaitAsync(s_waitTimeout).ConfigureAwait(false));

		// The cancellation belongs to the disposal, not to the request timeout, so it cannot count toward a connection restart.
		Assert.IsEmpty(client.MarkedUnhealthyGenerations);
	}

	[TestMethod]
	public async Task DisposeAsync_WhenAnotherCallerOwnsTeardown_CompletesOnlyAfterTeardownFinishes()
	{
		var disposeGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var client = new FakeLanguageServerClient { DisposeGate = disposeGate.Task };

		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		try
		{
			// The first caller owns teardown and blocks in the client's disposal until this test releases the gate.
			Task firstDisposeTask = provider.DisposeAsync().AsTask();
			Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.DisposeCallCount == 1, s_waitTimeout).ConfigureAwait(false));

			// A later caller must observe the teardown the first caller started instead of returning while it continues.
			Task secondDisposeTask = provider.DisposeAsync().AsTask();

			Task completedTask = await Task.WhenAny(secondDisposeTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
				.ConfigureAwait(false);

			Assert.AreNotSame(secondDisposeTask, completedTask, "A later dispose caller must wait for the teardown that is still running.");

			disposeGate.TrySetResult(true);

			await firstDisposeTask.ConfigureAwait(false);
			await secondDisposeTask.ConfigureAwait(false);

			Assert.AreEqual(1, client.DisposeCallCount);
		}
		finally
		{
			// Release the gate even when an assertion failed, so the client disposed at scope end cannot block.
			disposeGate.TrySetResult(true);
		}
	}

	[TestMethod]
	public async Task Dispose_WhenAnotherCallerOwnsTeardown_BlocksUntilTeardownFinishes()
	{
		var disposeGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var client = new FakeLanguageServerClient { DisposeGate = disposeGate.Task };

		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		try
		{
			// The asynchronous caller becomes the teardown owner before the synchronous caller is started on the pool,
			// so the synchronous caller is deterministically a later caller.
			Task firstDisposeTask = provider.DisposeAsync().AsTask();
			Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.DisposeCallCount == 1, s_waitTimeout).ConfigureAwait(false));

			var secondDisposeTask = Task.Run(provider.Dispose, TestContext.CancellationToken);

			Task completedTask = await Task.WhenAny(secondDisposeTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
				.ConfigureAwait(false);

			Assert.AreNotSame(
				secondDisposeTask,
				completedTask,
				"A later synchronous dispose caller must wait for the teardown that is still running."
			);

			disposeGate.TrySetResult(true);

			await firstDisposeTask.ConfigureAwait(false);
			await secondDisposeTask.ConfigureAwait(false);

			Assert.AreEqual(1, client.DisposeCallCount);
		}
		finally
		{
			// Release the gate even when an assertion failed, so the client disposed at scope end cannot block.
			disposeGate.TrySetResult(true);
		}
	}

	[TestMethod]
	public async Task Dispose_ClosesCallbackAdmissionAndDetachesClientEvents()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		int diagnosticsUpdates = 0;

		provider.DiagnosticsUpdated += (_, _) => diagnosticsUpdates++;

		provider.OpenDocument(s_filePath, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout).ConfigureAwait(false));

		client.PublishDiagnostics(new PublishDiagnosticsParams(new Uri(s_filePath).AbsoluteUri, null, []));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => diagnosticsUpdates == 1, s_waitTimeout).ConfigureAwait(false));

		provider.Dispose();

		// Raising diagnostics after disposal must neither invoke subscribers nor throw, and a late
		// subscription is dropped by the closed admission path.
		client.PublishDiagnostics(new PublishDiagnosticsParams(new Uri(s_filePath).AbsoluteUri, null, []));
		provider.DiagnosticsUpdated += (_, _) => diagnosticsUpdates++;

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, diagnosticsUpdates);
	}

	[TestMethod]
	public async Task Dispose_WhileADocumentUpdateIsRunning_CancelsTheRunningUpdate()
	{
		using var client = new FakeLanguageServerClient { IsReady = false };

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var updateEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var cancellationObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await provider
			.GetHoverAsync(
				filePath: s_filePath,
				documentText: Content,
				position: new TextPosition(0, 0),
				cancellationToken: TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		provider.OpenDocument(s_filePath, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout).ConfigureAwait(false));

		// The change notification is gated so the latest-only update stays running until the test disposes the
		// provider, and the handler records that its token observed the cancellation.
		client.SendNotificationHandler = async (method, _, cancellationToken) =>
		{
			if (!string.Equals(method, "textDocument/didChange", StringComparison.Ordinal))
				return;

			updateEntered.TrySetResult(true);

			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				cancellationObserved.TrySetResult(true);
				throw;
			}
		};

		provider.UpdateDocument(s_filePath, "line two");

		await updateEntered.Task.WaitAsync(s_waitTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// Disposal cancels every active latest-only update, including the one that is already running.
		provider.Dispose();

		Assert.IsTrue(
			await cancellationObserved.Task.WaitAsync(s_waitTimeout, TestContext.CancellationToken).ConfigureAwait(false),
			"A running document update must observe the disposal-driven cancellation."
		);
	}

	[TestMethod]
	public async Task DisposeAsync_DisposesTheClientOnce()
	{
		var client = new FakeLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		await provider.DisposeAsync().ConfigureAwait(false);
		await provider.DisposeAsync().ConfigureAwait(false);

		provider.Dispose();

		Assert.AreEqual(1, client.DisposeCallCount);
		Assert.IsTrue(client.IsDisposed);
		Assert.AreEqual(LanguageServerFeatureProviderState.Disposed, provider.State);
		Assert.IsFalse(provider.IsAvailable);
	}
}
