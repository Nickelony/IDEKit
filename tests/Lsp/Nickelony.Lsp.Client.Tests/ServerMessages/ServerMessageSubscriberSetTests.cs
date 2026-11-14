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
	public async Task InvokeServerRefreshRequested_NamesTheFeatureAndReachesOnlyTheRefreshSubscribers()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		var kinds = new ConcurrentQueue<ServerRefreshKind>();
		int diagnostics = 0;

		subscribers.AddServerRefreshSubscriber((_, args) => kinds.Enqueue(args.Kind));
		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref diagnostics));

		subscribers.InvokeServerRefreshRequested(ServerRefreshKind.SemanticTokens);
		subscribers.InvokeServerRefreshRequested(ServerRefreshKind.Diagnostics);

		await TestPolling.UntilAsync(() => subscribers.IsIdle && kinds.Count == 2, TestPolling.DefaultTimeout).ConfigureAwait(false);

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[ServerRefreshKind.SemanticTokens, ServerRefreshKind.Diagnostics],
			[.. kinds],
			SequenceOrder.InAnyOrder
		);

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

		subscribers.AddServerRefreshSubscriber(static (_, _) => throw new InvalidOperationException("refresh failure"));
		subscribers.AddServerRefreshSubscriber((_, _) => Interlocked.Increment(ref reached));

		subscribers.InvokeDiagnosticsPublished(
			DiagnosticsDocumentKey.FromUri(Document),
			ServerMessageTestHelpers.CreateDiagnostics(Document, "warning")
		);

		subscribers.InvokeServerRefreshRequested(ServerRefreshKind.SemanticTokens);

		await TestPolling.UntilAsync(() => subscribers.IsIdle && Volatile.Read(ref reached) == 2, TestPolling.DefaultTimeout).ConfigureAwait(false);

		string[] warnings = [.. logger.Logs.Where(static log => log.StartsWith("Warn|", StringComparison.Ordinal))];

		Assert.IsTrue(warnings.Any(static log => log.Contains("Diagnostics handler threw") && log.Contains("diagnostics failure")));
		Assert.IsTrue(warnings.Any(static log => log.Contains("Server refresh request handler threw") && log.Contains("refresh failure")));
	}

	[TestMethod]
	public async Task RemoveSubscriber_StopsTheDeliveryToThatKindOnly()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int removedRefreshes = 0;
		int keptDiagnostics = 0;

		void Removed(object? _1, ServerRefreshRequestedEventArgs _2) => Interlocked.Increment(ref removedRefreshes);

		subscribers.AddServerRefreshSubscriber(Removed);
		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref keptDiagnostics));
		subscribers.RemoveServerRefreshSubscriber(Removed);

		subscribers.InvokeServerRefreshRequested(ServerRefreshKind.SemanticTokens);

		subscribers.InvokeDiagnosticsPublished(
			DiagnosticsDocumentKey.FromUri(Document),
			ServerMessageTestHelpers.CreateDiagnostics(Document, "warning")
		);

		await TestPolling
			.UntilAsync(() => subscribers.IsIdle && Volatile.Read(ref keptDiagnostics) == 1, TestPolling.DefaultTimeout)
			.ConfigureAwait(false);

		await Task.Delay(TestPolling.AbsenceWindow).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref removedRefreshes));
	}

	[TestMethod]
	public async Task Complete_DropsTheDeliveriesOfEveryKindThatHaveNotStarted()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		ServerMessageSubscriberSet subscribers = Create(logger);

		int deliveries = 0;

		subscribers.AddDiagnosticsSubscriber((_, _) => Interlocked.Increment(ref deliveries));
		subscribers.AddServerRefreshSubscriber((_, _) => Interlocked.Increment(ref deliveries));

		subscribers.Complete();

		subscribers.InvokeDiagnosticsPublished(
			DiagnosticsDocumentKey.FromUri(Document),
			ServerMessageTestHelpers.CreateDiagnostics(Document, "late")
		);

		subscribers.InvokeServerRefreshRequested(ServerRefreshKind.SemanticTokens);
		subscribers.InvokeServerRefreshRequested(ServerRefreshKind.Diagnostics);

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
