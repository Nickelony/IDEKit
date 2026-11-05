using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class ServerMessageSubscriberSetTests
{
	private const string Document = "untitled:First";

	private readonly object _eventSender = new();

	[TestMethod]
	public async Task InvokeDiagnosticsPublished_DeliversThePayloadWithTheEventSenderToEverySubscriber()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		var senders = new ConcurrentQueue<object?>();
		var messages = new ConcurrentQueue<string?>();

		subscribers.AddDiagnosticsSubscriber(
			(sender, args) =>
			{
				senders.Enqueue(sender);
				messages.Enqueue(ServerMessageTestHelpers.FirstMessage(args.Parameters));
			}
		);

		subscribers.AddDiagnosticsSubscriber((_, args) => messages.Enqueue(ServerMessageTestHelpers.FirstMessage(args.Parameters)));

		subscribers.InvokeDiagnosticsPublished(
			DiagnosticsDocumentKey.FromUri(Document),
			ServerMessageTestHelpers.CreateDiagnostics(Document, "warning")
		);

		await TestPolling.UntilAsync(() => subscribers.IsIdle && messages.Count == 2, TestPolling.DefaultTimeout).ConfigureAwait(false);

		Assert.IsTrue(messages.All(static message => message == "warning"));
		Assert.AreSame(_eventSender, Assert.ContainsSingle(senders));
	}

	[TestMethod]
	public async Task InvokeSemanticTokensRefreshRequested_ReachesOnlyTheSemanticTokensSubscribers()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int semanticTokensRefreshes = 0;
		int diagnosticRefreshes = 0;
		int diagnostics = 0;

		subscribers.AddSemanticTokensRefreshSubscriber((_, _) => Interlocked.Increment(ref semanticTokensRefreshes));
		subscribers.AddDiagnosticRefreshSubscriber((_, _) => Interlocked.Increment(ref diagnosticRefreshes));
		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref diagnostics));

		subscribers.InvokeSemanticTokensRefreshRequested();

		await TestPolling
			.UntilAsync(() => subscribers.IsIdle && Volatile.Read(ref semanticTokensRefreshes) == 1, TestPolling.DefaultTimeout)
			.ConfigureAwait(false);

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref diagnosticRefreshes));
		Assert.AreEqual(0, Volatile.Read(ref diagnostics));
	}

	[TestMethod]
	public async Task InvokeDiagnosticRefreshRequested_ReachesOnlyTheDiagnosticRefreshSubscribers()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int semanticTokensRefreshes = 0;
		int diagnosticRefreshes = 0;
		int diagnostics = 0;

		subscribers.AddSemanticTokensRefreshSubscriber((_, _) => Interlocked.Increment(ref semanticTokensRefreshes));
		subscribers.AddDiagnosticRefreshSubscriber((_, _) => Interlocked.Increment(ref diagnosticRefreshes));
		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref diagnostics));

		subscribers.InvokeDiagnosticRefreshRequested();

		await TestPolling
			.UntilAsync(() => subscribers.IsIdle && Volatile.Read(ref diagnosticRefreshes) == 1, TestPolling.DefaultTimeout)
			.ConfigureAwait(false);

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref semanticTokensRefreshes));
		Assert.AreEqual(0, Volatile.Read(ref diagnostics));
	}

	[TestMethod]
	public async Task ASubscriberThatThrows_IsLoggedForItsKindAndTheLaterSubscribersStillRun()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int reached = 0;

		subscribers.AddDiagnosticsSubscriber(static (_, _) => throw new InvalidOperationException("diagnostics failure"));
		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref reached));

		subscribers.AddSemanticTokensRefreshSubscriber(static (_, _) => throw new InvalidOperationException("semantic tokens failure"));
		subscribers.AddSemanticTokensRefreshSubscriber((_, _) => Interlocked.Increment(ref reached));

		subscribers.AddDiagnosticRefreshSubscriber(static (_, _) => throw new InvalidOperationException("diagnostic refresh failure"));
		subscribers.AddDiagnosticRefreshSubscriber((_, _) => Interlocked.Increment(ref reached));

		subscribers.InvokeDiagnosticsPublished(
			DiagnosticsDocumentKey.FromUri(Document),
			ServerMessageTestHelpers.CreateDiagnostics(Document, "warning")
		);

		subscribers.InvokeSemanticTokensRefreshRequested();
		subscribers.InvokeDiagnosticRefreshRequested();

		await TestPolling.UntilAsync(() => subscribers.IsIdle && Volatile.Read(ref reached) == 3, TestPolling.DefaultTimeout).ConfigureAwait(false);

		string[] warnings = [.. logger.Logs.Where(static log => log.StartsWith("Warn|", StringComparison.Ordinal))];

		Assert.IsTrue(warnings.Any(static log => log.Contains("Diagnostics handler threw") && log.Contains("diagnostics failure")));

		Assert.IsTrue(
			warnings.Any(static log => log.Contains("Semantic tokens refresh request handler threw") && log.Contains("semantic tokens failure"))
		);

		Assert.IsTrue(
			warnings.Any(static log => log.Contains("Diagnostic refresh request handler threw") && log.Contains("diagnostic refresh failure"))
		);
	}

	[TestMethod]
	public async Task RemoveSubscriber_StopsTheDeliveryToThatKindOnly()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int removedSemanticTokensRefreshes = 0;
		int keptDiagnosticRefreshes = 0;

		void removed(object? _1, EventArgs _2) => Interlocked.Increment(ref removedSemanticTokensRefreshes);

		subscribers.AddSemanticTokensRefreshSubscriber(removed);
		subscribers.AddDiagnosticRefreshSubscriber((_, _) => Interlocked.Increment(ref keptDiagnosticRefreshes));
		subscribers.RemoveSemanticTokensRefreshSubscriber(removed);

		subscribers.InvokeSemanticTokensRefreshRequested();
		subscribers.InvokeDiagnosticRefreshRequested();

		await TestPolling
			.UntilAsync(() => subscribers.IsIdle && Volatile.Read(ref keptDiagnosticRefreshes) == 1, TestPolling.DefaultTimeout)
			.ConfigureAwait(false);

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref removedSemanticTokensRefreshes));
	}

	[TestMethod]
	public async Task Complete_DropsTheDeliveriesOfEveryKindThatHaveNotStarted()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int deliveries = 0;

		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref deliveries));
		subscribers.AddSemanticTokensRefreshSubscriber((_, _) => Interlocked.Increment(ref deliveries));
		subscribers.AddDiagnosticRefreshSubscriber((_, _) => Interlocked.Increment(ref deliveries));

		subscribers.Complete();

		subscribers.InvokeDiagnosticsPublished(
			DiagnosticsDocumentKey.FromUri(Document),
			ServerMessageTestHelpers.CreateDiagnostics(Document, "late")
		);

		subscribers.InvokeSemanticTokensRefreshRequested();
		subscribers.InvokeDiagnosticRefreshRequested();

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref deliveries));
	}

	private ServerMessageSubscriberSet Create(RecordingLogger logger)
	{
		return new(
			eventSender: _eventSender,
			documentKeyComparer: ServerMessageTestHelpers.DocumentKeyComparer,
			testHooks: LanguageServerClientTestHooks.None,
			logger
		);
	}
}
