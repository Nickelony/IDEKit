using Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class InlineValueControllerTests
{
	// The lines start at the offsets 0, 12 and 24, and the text is 32 characters long.
	private const string Source = "local a = 1\nlocal b = a\nprint(b)";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("values-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(300.0);

	private static readonly InlineValueContext s_stopped = new(FrameId: 1, StoppedLocation: new TextRange(12, 0));

	private static InlineValue TextValue(int offset = 6, string text = "a = 1") => new(new TextRange(offset, 1), InlineValueKind.Text, text);

	private static InlineValue Lookup(int offset = 22, string name = "a") => new(new TextRange(offset, 1), InlineValueKind.VariableLookup, name);

	private static InlineValue Expression(int offset = 30, string expression = "a + 1") =>
		new(new TextRange(offset, 1), InlineValueKind.EvaluatableExpression, expression);

	[TestMethod]
	public void WithoutAContext_AsksNothing_WhateverHappens()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		Assert.IsNull(controller.Context);

		controller.HandleTextChanged();
		controller.HandleViewportChanged();
		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlineValues);
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsEmpty(host.Shown);
	}

	[TestMethod]
	public void SettingTheContext_AsksAtOnce_ForTheVisibleRange_AndShowsTheTextValuesAsTheyAre()
	{
		using var host = new Host { Visible = new TextRange(0, 20) };
		using InlineValueController controller = host.Create();

		host.Provider.Answer = [TextValue(), TextValue(offset: 18, text: "b = a")];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		var expected = new InlineValueRequest(DocumentUri, documentText: Source, range: new TextRange(0, 20), context: s_stopped);

		Assert.AreEqual(expected, Assert.ContainsSingle(host.Provider.Requests).Request);
		Assert.AreEqual(new TextRange(0, 20), host.Shown[0].Range);
		Assert.AreSequenceEqual(["a = 1", "b = a"], host.Shown[0].Values.Select(value => value.Text));
		Assert.AreSequenceEqual([6, 18], host.Shown[0].Values.Select(value => value.Range.Offset));
		Assert.AreEqual(s_stopped, controller.Context);
	}

	[TestMethod]
	public void TheVisibleRange_IsClippedToTheText_AndSoIsTheStoppedLocation()
	{
		using var host = new Host { Visible = new TextRange(2, 5_000), Text = "local a" };
		using InlineValueController controller = host.Create();

		controller.Context = new InlineValueContext(FrameId: 4, StoppedLocation: new TextRange(30, 5));

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		InlineValueRequest request = host.Provider.Requests[0].Request;

		Assert.AreEqual(TextRange.FromBounds(2, 7), request.Range);
		Assert.AreEqual(new InlineValueContext(FrameId: 4, StoppedLocation: new TextRange(7, 0)), request.Context);
	}

	[TestMethod]
	public void WithoutAVisibleRange_AsksNothing()
	{
		using var host = new Host { Visible = null };
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntilIdle();
		host.Settle();

		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsEmpty(host.Shown);
	}

	[TestMethod]
	public void LookupsAndExpressions_AreEvaluatedOnTheDispatcher_AndShownAsNameEqualsResult()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		host.Evaluate = value => Task.FromResult<string?>(value.Kind == InlineValueKind.VariableLookup ? "1" : "2");
		host.Provider.Answer = [TextValue(text: "x = 4"), Lookup(), Expression()];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreSequenceEqual(["x = 4", "a = 1", "a + 1 = 2"], host.Shown[0].Values.Select(value => value.Text));
		Assert.AreEqual(2, host.Evaluations.Count);
		Assert.IsTrue(host.Evaluations.All(evaluation => evaluation.OnDispatcher), "The debugger of a host answers on the thread of its UI.");
	}

	[TestMethod]
	public void AValueThatTheDebuggerHasNoResultFor_IsLeftOut()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		host.Evaluate = value => Task.FromResult(value.Text == "a" ? null : "7");
		host.Provider.Answer = [Lookup(), Lookup(offset: 26, name: "b")];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual("b = 7", Assert.ContainsSingle(host.Shown[0].Values).Text);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public void AnEvaluationThatFails_LeavesOutOnlyItsValue_AndIsLogged()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		host.Evaluate = value =>
			value.Text switch
			{
				"a" => Task.FromException<string?>(new InvalidOperationException("The debugger failed.")),
				"b" => throw new InvalidOperationException("The hook failed."),
				_ => Task.FromResult<string?>("9"),
			};

		host.Provider.Answer = [Lookup(name: "a"), Lookup(offset: 26, name: "b"), Lookup(offset: 30, name: "c")];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual("c = 9", Assert.ContainsSingle(host.Shown[0].Values).Text);
		Assert.AreEqual(2, host.Logger.Entries.Count(entry => entry.EventId.Id == 1162));
	}

	[TestMethod]
	public void WithoutAnEvaluateHook_OnlyTheTextValuesAreShown()
	{
		using var host = new Host { HasEvaluator = false };
		using InlineValueController controller = host.Create();

		host.Provider.Answer = [Lookup(), TextValue(), Expression()];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual("a = 1", Assert.ContainsSingle(host.Shown[0].Values).Text);
	}

	[TestMethod]
	public void AnEditWhileTheValuesAreEvaluated_CancelsTheEvaluation_AndDropsTheAnswer()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		var evaluation = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.Evaluate = _ => evaluation.Task;
		host.Provider.Answer = [Lookup()];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Evaluations.Count == 1);

		controller.HandleTextChanged();

		Assert.IsTrue(host.Evaluations[0].Token.IsCancellationRequested);

		evaluation.SetResult("1");
		host.Settle();

		Assert.IsEmpty(host.Shown);
	}

	[TestMethod]
	public void AnEditWhileTheEvaluationWaitsForTheDispatcher_NeverAsksTheDebugger()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		request.Complete([Lookup()]);

		// The answer continues off the dispatcher thread, which queues the hop to the debugger and leaves it waiting for the next pump.
		Assert.IsTrue(SpinWait.SpinUntil(() => host.Dispatcher.QueuedCount > 0, TimeSpan.FromSeconds(5.0)));

		controller.HandleTextChanged();
		host.Settle();

		Assert.IsEmpty(host.Evaluations);
		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void SettingTheSameContext_AsksNothingMore_AndAnotherContextAsksAgain()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		controller.Context = s_stopped;
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests);

		controller.Context = s_stopped with { StoppedLocation = new TextRange(24, 0) };
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.AreEqual(new TextRange(24, 0), host.Provider.Requests[1].Request.Context.StoppedLocation);
	}

	[TestMethod]
	public void SettingNull_CancelsTheRequestInFlight_ClearsTheValues_AndAsksNothingMore()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		host.Provider.Answer = [TextValue()];
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.Context = null;

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.IsEmpty(host.Shown[^1].Values);
		Assert.AreEqual(new TextRange(0, Source.Length), host.Shown[^1].Range, "The whole text is cleared, whatever lines were shown.");

		int requestCount = host.Provider.Requests.Count;

		controller.HandleTextChanged();
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(requestCount, host.Provider.Requests);
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntilIdle();
		Assert.HasCount(1, host.Provider.Requests);

		for (int keystroke = 0; keystroke < 5; keystroke++)
		{
			host.Text += "x";
			controller.HandleTextChanged();
			host.Dispatcher.Advance(TimeSpan.FromMilliseconds(100.0));
		}

		Assert.HasCount(1, host.Provider.Requests);

		host.Dispatcher.Advance(s_debounceDelay);

		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual(Source + "xxxxx", host.Provider.Requests[1].Request.DocumentText);
	}

	[TestMethod]
	public void AnAnswerArrivingAfterAnEdit_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host();
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		host.Text = "changed";
		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([TextValue()]);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
	}

	[TestMethod]
	public void HandleViewportChanged_ToLinesTheAnswerCovers_AsksNothing()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Visible = new TextRange(10, 6);
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests);
	}

	[TestMethod]
	public void HandleViewportChanged_ToLinesTheAnswerDoesNotCover_AsksForThem()
	{
		using var host = new Host { Visible = new TextRange(0, 10) };
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Visible = new TextRange(10, 12);
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.AreEqual(new TextRange(10, 12), host.Provider.Requests[1].Request.Range);
		Assert.AreEqual(new TextRange(10, 12), host.Shown[1].Range);
	}

	[TestMethod]
	public void HandleViewportChanged_WhileARequestForTheseLinesRuns_LeavesItRunning()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlineValueController controller = host.Create();

		host.Provider.Hold = true;
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntilIdle();

		PendingRequest request = Assert.ContainsSingle(host.Provider.Requests);

		// The redraw that showing values causes reports the lines that are on show already.
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests);
		Assert.IsFalse(request.Token.IsCancellationRequested);

		request.Complete([TextValue()]);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual("a = 1", Assert.ContainsSingle(host.Shown[0].Values).Text);
	}

	[TestMethod]
	public void HandleViewportChanged_WhileARequestRuns_ToLinesItDoesNotCover_SupersedesIt()
	{
		using var host = new Host { Visible = new TextRange(0, 10) };
		using InlineValueController controller = host.Create();

		host.Provider.Hold = true;
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntilIdle();

		PendingRequest first = Assert.ContainsSingle(host.Provider.Requests);

		host.Visible = new TextRange(10, 12);
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.IsTrue(first.Token.IsCancellationRequested);
		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual(new TextRange(10, 12), host.Provider.Requests[1].Request.Range);
	}

	[TestMethod]
	public void HandleViewportChanged_AfterARequestWithoutAnAnswer_AsksAgain()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlineValueController controller = host.Create();

		host.Provider.Answer = null;
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntilIdle();
		Assert.HasCount(1, host.Provider.Requests);

		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void ARefresh_WhileARequestRuns_SupersedesIt()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlineValueController controller = host.Create();

		host.Provider.Hold = true;
		controller.Context = s_stopped;

		host.Dispatcher.PumpUntilIdle();

		PendingRequest first = Assert.ContainsSingle(host.Provider.Requests);

		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlineValues);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);

		Assert.IsTrue(first.Token.IsCancellationRequested);
	}

	[TestMethod]
	public void AnEdit_MakesTheCoveredRangeAskAgain()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void AValueOutsideTheRequestedRangeOrTheText_IsLeftOut()
	{
		using var host = new Host { Visible = new TextRange(0, 20) };
		using InlineValueController controller = host.Create();

		host.Provider.Answer =
		[
			TextValue(offset: 25, text: "below"),
			TextValue(offset: Source.Length, text: "past the text"),
			TextValue(offset: 6, text: "kept"),
		];

		controller.Context = s_stopped;

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual("kept", Assert.ContainsSingle(host.Shown[0].Values).Text);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheShownValues_AndLogsNothing()
	{
		using var host = new Host();
		host.Provider.Answer = [TextValue()];

		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = null;
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
		host.Settle();

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public void AnEmptyAnswer_ShowsNoValuesForTheRange()
	{
		using var host = new Host();
		host.Provider.Answer = [TextValue()];

		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1].Values);
	}

	[TestMethod]
	public void ARequestThatFails_KeepsTheShownValues_AndIsLogged()
	{
		using var host = new Host();
		host.Provider.Answer = [TextValue()];

		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1160));

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AThrowingShowHook_IsContainedAndLogged()
	{
		using var host = new Host { ShowFailure = new InvalidOperationException("The editor failed.") };
		host.Provider.Answer = [TextValue()];

		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1161));
	}

	[TestMethod]
	public void ARefreshOfInlineValues_AsksAgain_AndOtherRefreshesAreIgnored()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlayHints);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests, "A refresh of another feature asks nothing.");

		// The answer covers the visible range, so only a refresh makes the controller ask again.
		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlineValues);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
	}

	[TestMethod]
	public void Dispose_StopsListeningForRefreshes()
	{
		using var host = new Host();
		InlineValueController controller = host.Create();

		Assert.AreEqual(1, host.Provider.RefreshSubscriberCount);

		controller.Dispose();

		Assert.AreEqual(0, host.Provider.RefreshSubscriberCount);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheValues_AndRetiresTheController()
	{
		using var host = new Host();
		host.Provider.Answer = [TextValue()];

		using InlineValueController controller = host.Create();

		controller.Context = s_stopped;
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.HandleTextChanged();

		controller.HandleDocumentReplaced();
		controller.HandleDocumentReplaced();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[^1].Values);

		request.Complete([TextValue()]);
		controller.HandleTextChanged();
		controller.Context = s_stopped with { FrameId = 2 };
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(2, host.Shown);
		Assert.AreEqual(s_stopped, controller.Context, "A retired controller keeps the context it had.");
		Assert.AreEqual(0, host.DetachCount);
	}

	[TestMethod]
	public void Dispose_CallsDetachOnce_AndLaterCallsDoNothing()
	{
		using var host = new Host();
		InlineValueController controller = host.Create();

		controller.Dispose();
		controller.Dispose();

		controller.Context = s_stopped;
		controller.HandleTextChanged();
		controller.HandleViewportChanged();
		controller.HandleDocumentReplaced();

		Assert.AreEqual(1, host.DetachCount);
		Assert.IsEmpty(host.Provider.Requests);
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var hooks = new InlineValueControllerHooks
		{
			GetText = static () => string.Empty,
			GetVisibleRange = static () => null,
			ShowValues = static (_, _) => { },
		};

		var provider = new ScriptedInlineValueProvider();

		Assert.ThrowsExactly<ArgumentException>(() => new InlineValueController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlineValueController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlineValueController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlineValueController(DocumentUri, provider, hooks: null!, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineValueController(
				DocumentUri,
				provider,

				hooks: new InlineValueControllerHooks
				{
					GetText = null!,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowValues = hooks.ShowValues,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineValueController(
				DocumentUri,
				provider,

				hooks: new InlineValueControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = null!,
					ShowValues = hooks.ShowValues,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlineValueController(
				DocumentUri,
				provider,

				hooks: new InlineValueControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowValues = null!,
				},

				dispatcher
			)
		);

		Exception? offThreadFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new InlineValueController(DocumentUri, provider, hooks, dispatcher).Dispose();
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
		Assert.AreEqual(TimeSpan.FromMilliseconds(300.0), InlineValueControllerOptions.Default.DebounceDelay);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			InlineValueControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);
	}

	private sealed class PendingRequest(InlineValueRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<InlineValue>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal InlineValueRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<InlineValue>?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<InlineValue>? values) => _answer.TrySetResult(values);
	}

	private sealed class ScriptedInlineValueProvider : IInlineValueProvider, IFeatureRefreshSource
	{
		private EventHandler<FeatureRefreshRequestedEventArgs>? _refresh;

		internal List<PendingRequest> Requests { get; } = [];

		internal IReadOnlyList<InlineValue>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		internal int RefreshSubscriberCount => _refresh?.GetInvocationList().Length ?? 0;

		public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested
		{
			add => _refresh += value;
			remove => _refresh -= value;
		}

		internal void RaiseRefresh(FeatureRefreshKinds kind) => _refresh?.Invoke(this, new FeatureRefreshRequestedEventArgs(kind));

		public Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default)
		{
			var pending = new PendingRequest(request, cancellationToken);
			Requests.Add(pending);

			if (Hold)
				return pending.Answer;

			return Failure is { } failure ? Task.FromException<IReadOnlyList<InlineValue>?>(failure) : Task.FromResult(Answer);
		}
	}

	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedInlineValueProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal TextRange? Visible { get; set; } = new TextRange(0, Source.Length);

		internal bool HasEvaluator { get; init; } = true;

		internal Func<InlineValue, Task<string?>> Evaluate { get; set; } = static _ => Task.FromResult<string?>("0");

		internal List<(TextRange Range, IReadOnlyList<ResolvedInlineValue> Values)> Shown { get; } = [];

		internal List<(InlineValue Value, CancellationToken Token, bool OnDispatcher)> Evaluations { get; } = [];

		internal Exception? ShowFailure { get; init; }

		internal int DetachCount { get; private set; }

		internal InlineValueController Create()
		{
			var hooks = new InlineValueControllerHooks
			{
				GetText = () => Text,
				GetVisibleRange = () => Visible,

				ShowValues = (range, values) =>
				{
					Shown.Add((range, values));

					if (ShowFailure is { } failure)
						throw failure;
				},

				EvaluateAsync = HasEvaluator
					? (value, token) =>
					{
						Evaluations.Add((value, token, Dispatcher.CheckAccess()));
						return Evaluate(value);
					}
					: null,

				Detach = () => DetachCount++,
			};

			return new InlineValueController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: InlineValueControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);
		}

		internal PendingRequest StartHeldRequest(InlineValueController controller)
		{
			int requestCount = Provider.Requests.Count;

			Provider.Hold = true;
			controller.HandleTextChanged();
			Dispatcher.Advance(s_debounceDelay);

			Assert.HasCount(requestCount + 1, Provider.Requests);

			return Provider.Requests[^1];
		}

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
