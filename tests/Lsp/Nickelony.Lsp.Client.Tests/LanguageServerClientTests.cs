using System.Text;
using System.Text.Json;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed partial class LanguageServerClientTests
{
	// Shared defaults used by process-lifetime tests: shorter timeouts keep the real-process tail cheap without
	// weakening the assertions (a delayed JSON-RPC ack still completes well inside these budgets).
	private static readonly LanguageServerClientOptions s_defaultClientOptions = LanguageServerClientOptions.Default with
	{
		ShutdownRequestTimeout = TimeSpan.FromMilliseconds(1500),
		DisposeWaitTimeout = TimeSpan.FromMilliseconds(2000),
	};

	// A test that never looks at teardown messaging shortens the shutdown wait: a started client runs the protocol shutdown on disposal, and a
	// server that never answers it would hold the disposal for the whole timeout.
	private static readonly TimeSpan s_briefShutdownRequestTimeout = TimeSpan.FromMilliseconds(50);

	// The transport of the tests that build a client without starting it; its executable does not exist, so a connect fails.
	private static readonly StdioLanguageServerTransport s_exampleTransport = new("example-language-server.exe");

	private static readonly LanguageServerClientOptions s_briefTeardownClientOptions = s_defaultClientOptions with
	{
		ShutdownRequestTimeout = s_briefShutdownRequestTimeout,
	};

	private static bool HasAbandonedNotificationLog(RecordingLogger logger)
	{
		return logger.Logs.Any(log =>
			log.StartsWith("Debug|", StringComparison.Ordinal)
			&& log.Contains("abandoned language server connection task", StringComparison.OrdinalIgnoreCase)
			&& log.Contains("Simulated abandoned notification failure.", StringComparison.Ordinal)
		);
	}

	[TestMethod]
	public async Task DisposeAsync_WaitsForDetachedSessionCleanup()
	{
		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			hooks: null,
			options: s_defaultClientOptions
		);

		var queuedCleanup = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		FailedSessionTestHelpers.QueueBlockedDisposal(client.Composition.FailedSessionDisposer, queuedCleanup.Task);

		Task disposeTask = client.DisposeAsync().AsTask();

		Task completedTask = await Task.WhenAny(disposeTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreNotSame(disposeTask, completedTask);

		queuedCleanup.TrySetResult(true);
		await disposeTask.ConfigureAwait(false);
	}

	private static ClientRpcTarget CreateRpcTarget(LanguageServerClient client, long generation = 0) =>
		client.Composition.SessionFactory.CreateRpcTarget(generation);

	private static void CaptureServerCapabilities(LanguageServerClient client, InitializeResponse response) =>
		client.Composition.State.CaptureServerCapabilitiesForGeneration(client.ConnectionGeneration, response);

	private static void RecordStandardErrorLine(ConnectionSession session, string line) => session.RecordStandardErrorLine(line);

	private static InitializeResponse DeserializeInitializeResponse(string json)
	{
		return JsonSerializer.Deserialize<InitializeResponse>(json)
			?? throw new InvalidOperationException("Failed to deserialize the initialize response test payload.");
	}

	private static PublishDiagnosticsParams CreateDiagnosticsParameters(string uri, string message)
	{
		return new(
			uri,
			Version: null,

			Diagnostics:
			[
				new DiagnosticPayload(
					Range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)),
					Severity: null,
					message,
					Source: null,
					Code: null
				),
			]
		);
	}

	private static async Task WaitForStartupCancellationAsync(TaskCompletionSource<bool> sessionActivated, CancellationToken cancellationToken)
	{
		sessionActivated.TrySetResult(true);
		await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
	}

	// Holds a simulated transport until the caller cancels, then reports the cancellation as the plain
	// OperationCanceledException the startup contract surfaces: Task.Delay alone would surface TaskCanceledException,
	// which the exact-type assertions distinguish.
	private static async Task WaitForCancellationAsync(CancellationToken cancellationToken)
	{
		try
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) { }

		cancellationToken.ThrowIfCancellationRequested();
	}

	private static async Task AssertFaultedOrCanceledAsync(Task task)
	{
		try
		{
			await task.ConfigureAwait(false);
			Assert.Fail("Expected the task to fault or be canceled.");
		}
		catch (Exception exception) when (exception is not UnitTestAssertException)
		{
			Assert.IsTrue(task.IsFaulted || task.IsCanceled, $"Expected the task to fault or be canceled, but its status was '{task.Status}'.");
		}
	}

	// Deadline-bounded poll: the request id appears once the connection wrote the outgoing payload, so the wait
	// only fails red when the write never happens.
	private static async Task<int> WaitForRequestIdAsync(RecordingStream stream)
	{
		int requestId = 0;

		bool found = await TestPolling
			.ForConditionAsync(() => JsonRpcFrameTestHelpers.TryExtractRequestId(stream.GetWrittenBytes(), out requestId), TestPolling.DefaultTimeout)
			.ConfigureAwait(false);

		Assert.IsTrue(found, "Timed out waiting for the JSON-RPC request payload to be written.");

		return requestId;
	}

	// Deadline-bounded poll: the text appears once the connection wrote the outgoing payload, so the wait only
	// fails red when the write never happens.
	private static async Task<string> WaitForWrittenTextAsync(RecordingStream stream, string expectedText)
	{
		string writtenText = string.Empty;

		bool found = await TestPolling
			.ForConditionAsync(
				() =>
				{
					writtenText = Encoding.UTF8.GetString(stream.GetWrittenBytes());
					return writtenText.Contains(expectedText, StringComparison.Ordinal);
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);

		Assert.IsTrue(found, $"Timed out waiting for the written payload to contain '{expectedText}'.");

		return writtenText;
	}
}
