using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DocumentHighlightControllerTests
{
	private const string Source = "local count = 1\ncount = count + 1";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("highlight-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(250.0);

	private static readonly DocumentHighlight[] s_count =
	[
		new(TextRange.FromBounds(6, 11), DocumentHighlightKind.Write),
		new(TextRange.FromBounds(16, 21), DocumentHighlightKind.Write),
		new(TextRange.FromBounds(24, 29), DocumentHighlightKind.Read),
	];

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_WithTheTextAndTheCaret_AndShowsTheAnswer()
	{
		using var host = new Host { Caret = 8 };
		host.Provider.Answer = s_count;

		using DocumentHighlightController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		DocumentHighlightRequest request = Assert.ContainsSingle(host.Provider.Requests).Request;

		Assert.AreEqual(DocumentUri, request.DocumentUri);
		Assert.AreEqual(Source, request.DocumentText);
		Assert.AreEqual(8, request.CaretOffset);
		Assert.AreSequenceEqual(s_count, [.. host.Shown[0]]);
	}

	[TestMethod]
	public void HandleCaretMoved_RepeatedMoves_AskOnceWhereTheCaretRests()
	{
		using var host = new Host();
		using DocumentHighlightController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		for (int step = 0; step < 5; step++)
		{
			host.Caret = 20 + step;
			controller.HandleCaretMoved();
			host.Dispatcher.Advance(TimeSpan.FromMilliseconds(100.0));
		}

		Assert.HasCount(1, host.Provider.Requests);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual(24, host.Provider.Requests[1].Request.CaretOffset);
	}

	[TestMethod]
	public void HandleCaretMoved_WithinAShownOccurrence_KeepsItAndOutsideAllOfThemRemovesThem()
	{
		using var host = new Host { Caret = 8 };
		host.Provider.Answer = s_count;

		using DocumentHighlightController controller = host.Create();
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		// The caret travels inside the first occurrence and onto the edge of the second: the marks stay.
		host.Caret = 10;
		controller.HandleCaretMoved();
		host.Caret = 21;
		controller.HandleCaretMoved();

		Assert.HasCount(1, host.Shown);

		// The caret leaves every occurrence, so the marks go at once, before any answer arrives.
		host.Provider.Hold = true;
		host.Caret = 14;

		controller.HandleCaretMoved();

		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[1]);
	}

	[TestMethod]
	public void HandleTextChanged_RemovesTheShownOccurrencesAtOnce_AndAsksAgainAfterTheTextSettles()
	{
		using var host = new Host { Caret = 8 };
		host.Provider.Answer = s_count;

		using DocumentHighlightController controller = host.Create();
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Text = "x" + Source;
		host.Caret = 9;

		controller.HandleTextChanged();

		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[1]);
		Assert.HasCount(1, host.Provider.Requests);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual("x" + Source, host.Provider.Requests[1].Request.DocumentText);
		Assert.AreEqual(9, host.Provider.Requests[1].Request.CaretOffset);
	}

	[TestMethod]
	public void AnAnswerArrivingAfterTheCaretMoved_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host();
		using DocumentHighlightController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest request = host.StartHeldRequest(controller, caret: 8);

		// The caret moves on while the request is in flight, so its occurrences belong to a symbol the caret left.
		host.Caret = 25;
		controller.HandleCaretMoved();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete(s_count);
		host.Settle();

		Assert.IsEmpty(host.Shown);
	}

	[TestMethod]
	public void AStaleAnswer_IsDropped_AndTheAnswerToTheNewestCaretIsShown()
	{
		using var host = new Host();
		using DocumentHighlightController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest older = host.StartHeldRequest(controller, caret: 8);
		PendingRequest newer = host.StartHeldRequest(controller, caret: 25);

		newer.Complete([s_count[2]]);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		// The older answer arrives last, and it must not replace the newer one.
		older.Complete(s_count);
		host.Settle();

		Assert.HasCount(1, host.Shown);
		Assert.AreSequenceEqual([s_count[2]], [.. host.Shown[0]]);
	}

	[TestMethod]
	public void AnOccurrenceOutsideTheTextOrEmpty_IsLeftOut()
	{
		using var host = new Host { Text = "abc", Caret = 1 };

		host.Provider.Answer =
		[
			new DocumentHighlight(TextRange.FromBounds(0, 3), DocumentHighlightKind.Read),
			new DocumentHighlight(TextRange.FromBounds(2, 9), DocumentHighlightKind.Read),
			new DocumentHighlight(TextRange.FromBounds(1, 1), DocumentHighlightKind.Text),
		];

		using DocumentHighlightController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(TextRange.FromBounds(0, 3), Assert.ContainsSingle(host.Shown[0]).Range);
	}

	[TestMethod]
	public void AFailedRequest_KeepsTheShownOccurrences_AndLogsTheFailure()
	{
		using var host = new Host { Caret = 8 };
		host.Provider.Answer = s_count;

		using DocumentHighlightController controller = host.Create();
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Failure = new InvalidOperationException("The provider failed.");
		controller.HandleCaretMoved();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.HasCount(1, host.Shown);
		Assert.Contains(message => message.Contains("document highlight request failed", StringComparison.Ordinal), host.Logger.Messages);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheOccurrences_AndAsksNothingMore()
	{
		using var host = new Host { Caret = 8 };
		host.Provider.Answer = s_count;

		using DocumentHighlightController controller = host.Create();
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		controller.HandleDocumentReplaced();

		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[1]);

		controller.HandleCaretMoved();
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(1, host.Provider.Requests);
	}

	[TestMethod]
	public void Dispose_DetachesOnce_CancelsTheRequestInFlight_AndAsksNothingMore()
	{
		using var host = new Host();
		DocumentHighlightController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest request = host.StartHeldRequest(controller, caret: 8);

		controller.Dispose();
		controller.Dispose();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.AreEqual(1, host.DetachCount);

		request.Complete(s_count);
		controller.HandleCaretMoved();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.IsEmpty(host.Shown);
		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void Construction_RejectsAMissingArgumentOrHook()
	{
		using var host = new Host();
		DocumentHighlightControllerHooks hooks = host.Hooks();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(documentUri: null!, provider: host.Provider, hooks, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(DocumentUri, provider: null!, hooks, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(DocumentUri, provider: host.Provider, hooks, dispatcher: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(DocumentUri, provider: host.Provider, hooks: null!, dispatcher: host.Dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(
				DocumentUri,
				provider: host.Provider,

				hooks: new DocumentHighlightControllerHooks
				{
					GetText = null!,
					GetCaretOffset = hooks.GetCaretOffset,
					ShowHighlights = hooks.ShowHighlights,
				},

				dispatcher: host.Dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(
				DocumentUri,
				provider: host.Provider,

				hooks: new DocumentHighlightControllerHooks
				{
					GetText = hooks.GetText,
					GetCaretOffset = null!,
					ShowHighlights = hooks.ShowHighlights,
				},

				dispatcher: host.Dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new DocumentHighlightController(
				DocumentUri,
				provider: host.Provider,

				hooks: new DocumentHighlightControllerHooks
				{
					GetText = hooks.GetText,
					GetCaretOffset = hooks.GetCaretOffset,
					ShowHighlights = null!,
				},

				dispatcher: host.Dispatcher
			)
		);
	}

	[TestMethod]
	public void TheDebounceDelayOption_RejectsANegativeValue()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			_ = DocumentHighlightControllerOptions.Default with { DebounceDelay = TimeSpan.FromMilliseconds(-1.0) }
		);
	}

	private sealed class PendingRequest(DocumentHighlightRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<DocumentHighlight>> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal DocumentHighlightRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<DocumentHighlight>> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<DocumentHighlight> highlights) => _answer.TrySetResult(highlights);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private sealed class ScriptedProvider : IDocumentHighlightProvider
	{
		internal List<PendingRequest> Requests { get; } = [];

		internal IReadOnlyList<DocumentHighlight> Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
			DocumentHighlightRequest request,
			CancellationToken cancellationToken = default
		)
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

		internal ScriptedProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal int Caret { get; set; }

		internal List<IReadOnlyList<DocumentHighlight>> Shown { get; } = [];

		internal int DetachCount { get; private set; }

		internal DocumentHighlightControllerHooks Hooks()
		{
			return new DocumentHighlightControllerHooks
			{
				GetText = () => Text,
				GetCaretOffset = () => Caret,
				ShowHighlights = Shown.Add,
				Detach = () => DetachCount++,
			};
		}

		internal DocumentHighlightController Create()
		{
			return new DocumentHighlightController(
				DocumentUri,
				Provider,
				hooks: Hooks(),
				Dispatcher,

				options: DocumentHighlightControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);
		}

		// A caret move starts the request once the caret rests, and the provider holds its answer until the test completes it.
		internal PendingRequest StartHeldRequest(DocumentHighlightController controller, int caret)
		{
			int requestCount = Provider.Requests.Count;

			Provider.Hold = true;
			Caret = caret;

			controller.HandleCaretMoved();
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
