using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class FoldingControllerTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("folding-test.lua");
	private const string Function = "function f()\n  body\nend";

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(300.0);

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_AndShowsTheRangesAsOffsets()
	{
		using var host = new Host();
		using FoldingController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		host.Provider.Answer = [new FoldingRange(0, 2)];
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.HasCount(1, host.Provider.Requests);
		Assert.AreEqual(new FoldingRangeRequest(DocumentUri, Function), host.Provider.Requests[0].Request);
		Assert.AreEqual(TextRange.FromBounds(12, 23), Assert.ContainsSingle(host.Shown[0]).Range);
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		Assert.HasCount(1, host.Provider.Requests);

		// Each edit restarts the delay, so five keystrokes 100 milliseconds apart ask nothing until the last one settles.
		for (int keystroke = 0; keystroke < 5; keystroke++)
		{
			host.Text += "x";
			controller.HandleTextChanged();
			host.Dispatcher.Advance(TimeSpan.FromMilliseconds(100.0));
		}

		Assert.HasCount(1, host.Provider.Requests);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual(Function + "xxxxx", host.Provider.Requests[1].Request.DocumentText);
	}

	[TestMethod]
	public void AnswerArrivingAfterAnEdit_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host();
		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		// The edit lands while the request is in flight: its lines describe text that is gone.
		host.Text = "changed";
		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([new FoldingRange(0, 2)]);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
	}

	[TestMethod]
	public void AStaleAnswer_IsDropped_AndTheAnswerToTheNewestTextIsShown()
	{
		using var host = new Host();
		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest older = host.StartHeldRequest(controller);

		host.Text = "a\nb\nc\nd";
		controller.HandleTextChanged();

		PendingRequest newer = host.StartHeldRequest(controller);

		// The older answer arrives last, and it must not replace the newer one.
		newer.Complete([new FoldingRange(1, 3)]);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		older.Complete([new FoldingRange(0, 2)]);
		host.Settle();

		Assert.HasCount(2, host.Shown);
		Assert.AreEqual(TextRange.FromBounds(3, 7), Assert.ContainsSingle(host.Shown[^1]).Range);
	}

	[TestMethod]
	public void ARangePastTheEndOfTheText_IsClampedOrDropped()
	{
		using var host = new Host();

		host.Text = "a\nb\nc";
		host.Provider.Answer = [new FoldingRange(0, 90), new FoldingRange(7, 9), new FoldingRange(2, 8)];

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(TextRange.FromBounds(1, 5), Assert.ContainsSingle(host.Shown[0]).Range);
	}

	[TestMethod]
	public void AnEmptyAnswer_ShowsNoFolds()
	{
		using var host = new Host();
		host.Provider.Answer = [new FoldingRange(0, 2)];

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1]);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheShownFolds_AndLogsNothing()
	{
		using var host = new Host();
		host.Provider.Answer = [new FoldingRange(0, 2)];

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = null;
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
		host.Settle();

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);

		// The next answer is shown as usual.
		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1]);
	}

	[TestMethod]
	public void ARequestThatFails_KeepsTheShownFolds_AndIsLogged()
	{
		using var host = new Host();
		host.Provider.Answer = [new FoldingRange(0, 2)];

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1060));

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AProviderAnswerWithNullEntries_ShowsTheOthers()
	{
		using var host = new Host();
		host.Provider.Answer = [new FoldingRange(0, 2), null!, new FoldingRange(1, 2)];

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.HasCount(2, host.Shown[0]);
	}

	[TestMethod]
	public void AThrowingShowHook_IsContainedAndLogged()
	{
		using var host = new Host();

		host.Provider.Answer = [new FoldingRange(0, 2)];
		host.ShowFailure = new InvalidOperationException("The editor failed.");

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1061));
	}

	[TestMethod]
	public void Dispose_CancelsTheRequestInFlight_DropsItsAnswer_AndDetachesOnce()
	{
		using var host = new Host();
		FoldingController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		// The edit arms the debounce timer, which disposal cancels.
		controller.HandleTextChanged();

		controller.Dispose();
		controller.Dispose();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.AreEqual(1, host.DetachCount);

		request.Complete([new FoldingRange(0, 2)]);
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheFolds_CancelsTheRequestInFlight_AndAsksNothingMore()
	{
		using var host = new Host();
		host.Provider.Answer = [new FoldingRange(0, 2)];

		using FoldingController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		// The edit arms the debounce timer, which the swap cancels, and a second call does nothing.
		controller.HandleTextChanged();

		controller.HandleDocumentReplaced();
		controller.HandleDocumentReplaced();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[^1]);

		request.Complete([new FoldingRange(0, 2)]);
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(2, host.Shown);
		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual(0, host.DetachCount);
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var hooks = new FoldingControllerHooks(static () => string.Empty, static _ => { });
		var provider = new ScriptedFoldingRangeProvider();

		Assert.ThrowsExactly<ArgumentException>(() => new FoldingController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FoldingController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FoldingController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FoldingController(DocumentUri, provider, hooks: default, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FoldingController(DocumentUri, provider, hooks: hooks with { GetText = null! }, dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FoldingController(DocumentUri, provider, hooks: hooks with { ShowFolds = null! }, dispatcher)
		);

		Exception? offThreadFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new FoldingController(DocumentUri, provider, hooks, dispatcher).Dispose();
			}
			catch (Exception exception)
			{
				offThreadFailure = exception;
			}
		});

		thread.Start();
		thread.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(offThreadFailure);
	}

	[TestMethod]
	public void Options_DefaultDebounceDelayAndValidation()
	{
		Assert.AreEqual(TimeSpan.FromMilliseconds(300.0), FoldingControllerOptions.Default.DebounceDelay);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			FoldingControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);
	}

	/// <summary>A request the provider received, which a test completes when the provider holds its answers.</summary>
	private sealed class PendingRequest(FoldingRangeRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<FoldingRange>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal FoldingRangeRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<FoldingRange>?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<FoldingRange>? ranges) => _answer.TrySetResult(ranges);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private sealed class ScriptedFoldingRangeProvider : IFoldingRangeProvider
	{
		internal List<PendingRequest> Requests { get; } = [];

		internal IReadOnlyList<FoldingRange>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
		{
			var pending = new PendingRequest(request, cancellationToken);
			Requests.Add(pending);

			if (!Hold)
			{
				if (Failure is { } failure)
					pending.Fail(failure);
				else
					pending.Complete(Answer);
			}

			return pending.Answer;
		}
	}

	/// <summary>Owns the dispatcher, the provider and the editor hooks one controller test drives.</summary>
	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedFoldingRangeProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Function;

		internal List<IReadOnlyList<FoldPlan>> Shown { get; } = [];

		internal Exception? ShowFailure { get; set; }

		internal int DetachCount { get; private set; }

		internal FoldingController Create()
		{
			var hooks = new FoldingControllerHooks(
				GetText: () => Text,

				ShowFolds: folds =>
				{
					Shown.Add(folds);

					if (ShowFailure is { } failure)
						throw failure;
				},

				Detach: () => DetachCount++
			);

			return new FoldingController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: FoldingControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);
		}

		// An edit starts the request once the text settles, and the provider holds its answer until the test completes it.
		internal PendingRequest StartHeldRequest(FoldingController controller)
		{
			int requestCount = Provider.Requests.Count;

			Provider.Hold = true;
			controller.HandleTextChanged();
			Dispatcher.Advance(s_debounceDelay);

			Assert.HasCount(requestCount + 1, Provider.Requests);

			return Provider.Requests[^1];
		}

		// Runs the dispatcher for a short wall-clock window, so an answer that should be dropped has had every chance to be shown.
		internal void Settle()
		{
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();

			while (stopwatch.Elapsed < TimeSpan.FromMilliseconds(100.0))
			{
				Dispatcher.PumpUntilIdle();
				Thread.Sleep(5);
			}

			Dispatcher.PumpUntilIdle();
		}

		public void Dispose()
		{
			Logger.Dispose();
			Dispatcher.Dispose();
		}
	}
}
