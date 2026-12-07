using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DocumentSymbolControllerTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("symbols-test.lua");
	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(300.0);
	private static readonly TimeSpan s_waitLimit = TimeSpan.FromSeconds(10.0);

	private static readonly DocumentSymbol s_symbol = new("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 12));

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_AndPublishesTheSymbolsWithTheirLineMap()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		Assert.AreEqual(0, host.Provider.CallCount);
		Assert.AreSame(DocumentSymbolSnapshot.Empty, controller.Snapshot);

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		Assert.AreEqual(1, host.Provider.CallCount);
		Assert.AreEqual(new DocumentSymbolRequest(DocumentUri, host.Text), host.Provider.Requests[0]);
		Assert.AreSame(s_symbol, Assert.ContainsSingle(controller.Snapshot.Symbols));
		Assert.AreEqual(2, controller.Snapshot.LineMap.LineCount);
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		for (int keystroke = 0; keystroke < 5; keystroke++)
		{
			host.Text += "x";
			controller.HandleTextChanged();
			host.Dispatcher.Advance(TimeSpan.FromMilliseconds(100.0));
		}

		Assert.AreEqual(1, host.Provider.CallCount);

		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2);

		Assert.AreEqual("function f()\nendxxxxx", host.Provider.Requests[1].DocumentText);
	}

	[TestMethod]
	public void IsSnapshotCurrent_IsFalseFromAnEditUntilTheAnswerToIt()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		Assert.IsTrue(controller.IsSnapshotCurrent);

		controller.HandleTextChanged();

		Assert.IsFalse(controller.IsSnapshotCurrent);

		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.ChangedCount == 2);

		Assert.IsTrue(controller.IsSnapshotCurrent);
	}

	[TestMethod]
	public void IsSnapshotCurrent_StaysFalseWhenTheAnswerToTheEditFails()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Provider.Failure = () => new InvalidOperationException("boom");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2);
		host.Dispatcher.PumpUntilIdle();

		Assert.IsFalse(controller.IsSnapshotCurrent);
		Assert.AreSame(s_symbol, Assert.ContainsSingle(controller.Snapshot.Symbols));
	}

	[TestMethod]
	public void IsSnapshotCurrent_IsFalseUntilTheFirstAnswer()
	{
		using var host = new Host();
		host.Provider.Gate = new TaskCompletionSource<bool>();
		using DocumentSymbolController controller = host.Create();

		Assert.IsFalse(controller.IsSnapshotCurrent);

		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 1);

		Assert.IsFalse(controller.IsSnapshotCurrent);

		host.Provider.Gate.TrySetResult(true);
		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		Assert.IsTrue(controller.IsSnapshotCurrent);
	}

	[TestMethod]
	public void IsSnapshotCurrent_StaysFalseWhenTheFirstAnswerIsNull()
	{
		using var host = new Host();
		host.Provider.Symbols = null;
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 1);
		host.Dispatcher.PumpUntilIdle();

		Assert.IsFalse(controller.IsSnapshotCurrent);
		Assert.AreSame(DocumentSymbolSnapshot.Empty, controller.Snapshot);
		Assert.AreEqual(0, host.ChangedCount);
	}

	[TestMethod]
	public void IsSnapshotCurrent_StaysFalseWhenTheFirstRequestFails()
	{
		using var host = new Host();
		host.Provider.Failure = () => new InvalidOperationException("boom");
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 1);
		host.Dispatcher.PumpUntilIdle();

		Assert.IsFalse(controller.IsSnapshotCurrent);
		Assert.AreSame(DocumentSymbolSnapshot.Empty, controller.Snapshot);
		Assert.AreEqual(0, host.ChangedCount);
	}

	[TestMethod]
	public void AnswerArrivingAfterAnEdit_IsDropped()
	{
		using var host = new Host();
		host.Provider.Gate = new TaskCompletionSource<bool>();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 1);

		host.Text = "changed";
		controller.HandleTextChanged();
		host.Provider.Gate.TrySetResult(true);
		host.Dispatcher.PumpUntilIdle();
		Thread.Sleep(50);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(0, host.ChangedCount);
		Assert.IsEmpty(controller.Snapshot.Symbols);
	}

	[TestMethod]
	public void FailedRequest_KeepsTheSymbolsOnShow_AndLogsTheFailure()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Provider.Failure = () => new InvalidOperationException("boom");
		host.Text += "x";

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1070));

		Assert.AreSame(s_symbol, Assert.ContainsSingle(controller.Snapshot.Symbols));
		Assert.AreEqual(1, host.ChangedCount);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheSymbolsOnShow_AndAnEmptyAnswerClearsThem()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		// A provider with no answer says nothing about the document, so the symbols on show stay and nothing changes.
		host.Provider.Symbols = null;
		host.Text += "x";

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreSame(s_symbol, Assert.ContainsSingle(controller.Snapshot.Symbols));
		Assert.AreEqual(1, host.ChangedCount);

		// An empty list says that the document has no symbols, so the outline empties.
		host.Provider.Symbols = [];
		host.Text += "y";

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.ChangedCount == 2);

		Assert.IsEmpty(controller.Snapshot.Symbols);
	}

	[TestMethod]
	public void HandleDocumentReplaced_ClearsTheSnapshot_AndAsksNothingMore()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		controller.HandleDocumentReplaced();

		Assert.IsEmpty(controller.Snapshot.Symbols);
		Assert.IsTrue(controller.IsSnapshotCurrent);
		Assert.AreEqual(2, host.ChangedCount);

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(1, host.Provider.CallCount);
	}

	[TestMethod]
	public void RefreshAsync_AsksAtOnceWithoutTheDebounceDelay_AndCompletesAfterThePublication()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Text += "x";
		controller.HandleTextChanged();

		Assert.IsFalse(controller.IsSnapshotCurrent);

		Task refresh = controller.RefreshAsync();
		host.Dispatcher.PumpUntil(() => refresh.IsCompleted);
		refresh.GetAwaiter().GetResult();

		Assert.AreEqual(2, host.Provider.CallCount);
		Assert.AreEqual("function f()\nendx", host.Provider.Requests[1].DocumentText);
		Assert.AreEqual(2, host.ChangedCount);
		Assert.IsTrue(controller.IsSnapshotCurrent);

		// The scheduled request of the edit was canceled, so the delay asks nothing more.
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(2, host.Provider.CallCount);
	}

	[TestMethod]
	public void RefreshAsync_AFailedRequest_CompletesWithoutFaulting_AndKeepsTheSymbolsOnShow()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Provider.Failure = () => new InvalidOperationException("boom");

		Task refresh = controller.RefreshAsync();
		host.Dispatcher.PumpUntil(() => refresh.IsCompleted);
		refresh.GetAwaiter().GetResult();

		Assert.IsTrue(host.Logger.Entries.Any(entry => entry.EventId.Id == 1070));
		Assert.AreSame(s_symbol, Assert.ContainsSingle(controller.Snapshot.Symbols));
	}

	[TestMethod]
	public void RefreshAsync_AnEditWhileTheRequestRuns_DropsTheAnswer_AndCompletesNormally()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Provider.Gate = new TaskCompletionSource<bool>();

		Task refresh = controller.RefreshAsync();
		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2);

		host.Text += "x";
		controller.HandleTextChanged();
		host.Provider.Gate.TrySetResult(true);

		host.Dispatcher.PumpUntil(() => refresh.IsCompleted);

		// The edit canceled the request and dropped its answer, which is no cancellation of the caller.
		Assert.AreEqual(TaskStatus.RanToCompletion, refresh.Status);
		Assert.AreEqual(1, host.ChangedCount);
		Assert.IsFalse(controller.IsSnapshotCurrent);
	}

	[TestMethod]
	public void RefreshAsync_TokenCanceledBeforeTheCall_ThrowsAndLeavesTheScheduledRequest()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		controller.HandleTextChanged();

		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		Task refresh = controller.RefreshAsync(cancellation.Token);

		Assert.IsTrue(refresh.IsCanceled);
		Assert.AreEqual(1, host.Provider.CallCount);

		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.ChangedCount == 2);

		Assert.AreEqual(2, host.Provider.CallCount);
	}

	[TestMethod]
	public void RefreshAsync_TokenCanceledWhileTheRequestRuns_CancelsTheTask()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Provider.Gate = new TaskCompletionSource<bool>();

		using var cancellation = new CancellationTokenSource();

		Task refresh = controller.RefreshAsync(cancellation.Token);
		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2);

		cancellation.Cancel();
		host.Dispatcher.PumpUntil(() => refresh.IsCompleted);

		Assert.IsTrue(refresh.IsCanceled);
		Assert.AreEqual(1, host.ChangedCount);
	}

	[TestMethod]
	public void RefreshAsync_TokenCanceledAfterAnEdit_LeavesARequestScheduledForTheEdit()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		// The edit schedules a request, and the refresh takes that request over.
		host.Text += "x";
		controller.HandleTextChanged();

		Assert.IsFalse(controller.IsSnapshotCurrent);

		host.Provider.Gate = new TaskCompletionSource<bool>();

		using var cancellation = new CancellationTokenSource();

		Task refresh = controller.RefreshAsync(cancellation.Token);
		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2);

		cancellation.Cancel();
		host.Dispatcher.PumpUntil(() => refresh.IsCompleted);

		Assert.IsTrue(refresh.IsCanceled);

		// Nothing answered the edit, so the delay of the edit still has to ask once more.
		host.Provider.Gate = null;
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.ChangedCount == 2);

		Assert.AreEqual(3, host.Provider.CallCount);
		Assert.AreEqual("function f()\nendx", host.Provider.Requests[2].DocumentText);
		Assert.IsTrue(controller.IsSnapshotCurrent);
	}

	[TestMethod]
	public void RefreshAsync_TokenCanceledOffTheDispatcherThread_AShutDownDispatcherDoesNotReplaceTheCancellation()
	{
		// A dispatcher without a synchronization context resumes the refresh on the thread that canceled it, which is not the dispatcher thread.
		using var host = new Host(installSynchronizationContext: false);

		var dispatcher = new RejectingPostDispatcher(host.Dispatcher);

		using DocumentSymbolController controller = host.Create(dispatcher);

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		host.Provider.Gate = new TaskCompletionSource<bool>();

		using var cancellation = new CancellationTokenSource();

		Task refresh = controller.RefreshAsync(cancellation.Token);

		host.Dispatcher.PumpUntil(() => host.Provider.CallCount == 2, s_waitLimit);

		// The dispatcher has shut down, so it rejects the post that re-arms the request.
		dispatcher.RejectsPosts = true;

		Task canceling = Task.Run(cancellation.Cancel);

		host.Dispatcher.PumpUntil(() => refresh.IsCompleted && canceling.IsCompleted, s_waitLimit);

		Assert.IsTrue(refresh.IsCanceled);
		Assert.AreEqual(1, dispatcher.RejectedPostCount);
	}

	[TestMethod]
	public void RefreshAsync_AfterDisposalOrADocumentReplacement_CompletesWithoutAsking()
	{
		using var host = new Host();
		DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		controller.HandleDocumentReplaced();

		Assert.IsTrue(controller.RefreshAsync().IsCompletedSuccessfully);

		controller.Dispose();

		Assert.IsTrue(controller.RefreshAsync().IsCompletedSuccessfully);
		Assert.AreEqual(1, host.Provider.CallCount);
	}

	[TestMethod]
	public void RefreshAsync_FromAnotherThread_FaultsTheTask()
	{
		using var host = new Host();
		using DocumentSymbolController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.ChangedCount == 1);

		Task? refresh = null;
		var thread = new Thread(() => refresh = controller.RefreshAsync());

		thread.Start();
		thread.Join();

		Assert.IsNotNull(refresh);
		Assert.IsTrue(refresh.IsFaulted);
		Assert.IsInstanceOfType<InvalidOperationException>(refresh.Exception?.InnerException);
		Assert.AreEqual(1, host.Provider.CallCount);
	}

	[TestMethod]
	public void Dispose_CallsTheDetachHookOnce()
	{
		using var host = new Host();
		DocumentSymbolController controller = host.Create();

		controller.Dispose();
		controller.Dispose();

		Assert.AreEqual(1, host.DetachCount);
	}

	[TestMethod]
	public void Creation_NullArguments_Throw()
	{
		using var host = new Host();
		var hooks = new DocumentSymbolControllerHooks(() => string.Empty);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentSymbolController(documentUri: null!, provider: host.Provider, hooks, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentSymbolController(DocumentUri, provider: null!, hooks, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentSymbolController(DocumentUri, provider: host.Provider, hooks, dispatcher: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentSymbolController(DocumentUri, provider: host.Provider, hooks: default, dispatcher: host.Dispatcher)
		);
	}

	// A dispatcher that has shut down: it still answers the thread checks, and it rejects a post as the dispatchers of the engines do.
	private sealed class RejectingPostDispatcher(IUiDispatcher inner) : IUiDispatcher
	{
		private int _rejectedPostCount;

		public bool RejectsPosts { get; set; }
		public int RejectedPostCount => Volatile.Read(ref _rejectedPostCount);

		public bool CheckAccess() => inner.CheckAccess();
		public void VerifyAccess() => inner.VerifyAccess();
		public void Invoke(Action callback) => inner.Invoke(callback);
		public TResult Invoke<TResult>(Func<TResult> callback) => inner.Invoke(callback);
		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default) => inner.InvokeAsync(callback, cancellationToken);

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal)
		{
			if (!RejectsPosts)
			{
				inner.Post(callback, priority);
				return;
			}

			Interlocked.Increment(ref _rejectedPostCount);
			throw new InvalidOperationException("The dispatcher has shut down.");
		}

		public IDisposable Schedule(TimeSpan delay, Action callback) => inner.Schedule(delay, callback);
	}

	private sealed class Host(bool installSynchronizationContext = true) : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext);

		internal RecordingDocumentSymbolProvider Provider { get; } = new(s_symbol);

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = "function f()\nend";

		internal int ChangedCount { get; private set; }

		internal int DetachCount { get; private set; }

		internal DocumentSymbolController Create(IUiDispatcher? dispatcher = null)
		{
			var controller = new DocumentSymbolController(
				DocumentUri,
				Provider,
				hooks: new DocumentSymbolControllerHooks(GetText: () => Text, Detach: () => DetachCount++),
				dispatcher ?? Dispatcher,

				options: DocumentSymbolControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);

			controller.Changed += (_, _) => ChangedCount++;

			return controller;
		}

		public void Dispose()
		{
			Logger.Dispose();
			Dispatcher.Dispose();
		}
	}
}
