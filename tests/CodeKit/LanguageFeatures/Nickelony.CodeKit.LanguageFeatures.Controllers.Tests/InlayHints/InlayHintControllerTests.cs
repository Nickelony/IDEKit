using Nickelony.CodeKit.LanguageFeatures.Controllers.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class InlayHintControllerTests
{
	private const string Source = "foo(1, 2)\nbar(3)\nbaz()";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("hint-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(300.0);

	private static InlayHint Hint(int offset = 4, string label = "a:") => new(offset, label, InlayHintKind.Parameter) { PaddingRight = true };

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_ForTheVisibleRange_AndShowsTheHints()
	{
		using var host = new Host { Visible = new TextRange(0, 10) };
		using InlayHintController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		InlayHint hint = Hint();
		host.Provider.Answer = [hint];
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.HasCount(1, host.Provider.Requests);
		Assert.AreEqual(new InlayHintRequest(DocumentUri, Source, new TextRange(0, 10)), host.Provider.Requests[0].Request);
		Assert.AreEqual(new TextRange(0, 10), host.Shown[0].Range);
		Assert.AreSame(hint, Assert.ContainsSingle(host.Shown[0].Hints));
	}

	[TestMethod]
	public void TheVisibleRange_IsClippedToTheText()
	{
		using var host = new Host { Visible = new TextRange(5, 5_000) };
		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(TextRange.FromBounds(5, Source.Length), host.Provider.Requests[0].Request.Range);
	}

	[TestMethod]
	public void WithoutAVisibleRange_AsksNothing()
	{
		using var host = new Host { Visible = null };
		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		host.Settle();

		Assert.IsEmpty(host.Provider.Requests);
		Assert.IsEmpty(host.Shown);
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using InlayHintController controller = host.Create();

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
	public void AnswerArrivingAfterAnEdit_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host();
		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		host.Text = "changed";
		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([Hint()]);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
	}

	[TestMethod]
	public void HandleViewportChanged_ToLinesTheAnswerCovers_AsksNothing()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlayHintController controller = host.Create();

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
		using InlayHintController controller = host.Create();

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

		host.Provider.Hold = true;

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest request = Assert.ContainsSingle(host.Provider.Requests);

		// The redraw that showing hints causes reports the lines that are on show already.
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests);
		Assert.IsFalse(request.Token.IsCancellationRequested);

		request.Complete([Hint()]);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual("a:", Assert.ContainsSingle(host.Shown[0].Hints).Label);
	}

	[TestMethod]
	public void HandleViewportChanged_WhileARequestRuns_ToLinesItDoesNotCover_SupersedesIt()
	{
		using var host = new Host { Visible = new TextRange(0, 10) };

		host.Provider.Hold = true;

		using InlayHintController controller = host.Create();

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

		host.Provider.Answer = null;

		using InlayHintController controller = host.Create();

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

		host.Provider.Hold = true;

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		PendingRequest first = Assert.ContainsSingle(host.Provider.Requests);

		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlayHints);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);

		Assert.IsTrue(first.Token.IsCancellationRequested);
	}

	[TestMethod]
	public void AnEdit_MakesTheCoveredRangeAskAgain()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void AHintOutsideTheTextOfTheRequest_IsLeftOut()
	{
		using var host = new Host();
		host.Provider.Answer = [Hint(offset: Source.Length + 10), Hint()];

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(4, Assert.ContainsSingle(host.Shown[0].Hints).Offset);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheShownHints_AndLogsNothing()
	{
		using var host = new Host();
		host.Provider.Answer = [Hint()];

		using InlayHintController controller = host.Create();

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
	public void AnEmptyAnswer_ShowsNoHintsForTheRange()
	{
		using var host = new Host();
		host.Provider.Answer = [Hint()];

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1].Hints);
	}

	[TestMethod]
	public void ARequestThatFails_KeepsTheShownHints_AndIsLogged()
	{
		using var host = new Host();
		host.Provider.Answer = [Hint()];

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1120));

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AThrowingShowHook_IsContainedAndLogged()
	{
		using var host = new Host { ShowFailure = new InvalidOperationException("The editor failed.") };
		host.Provider.Answer = [Hint()];

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1121));
	}

	[TestMethod]
	public void IsEnabled_False_CancelsTheRequestInFlight_ClearsTheHints_AndAsksNothingMore()
	{
		using var host = new Host();
		host.Provider.Answer = [Hint()];

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.IsEnabled = false;

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.IsEmpty(host.Shown[^1].Hints);
		Assert.AreEqual(new TextRange(0, Source.Length), host.Shown[^1].Range, "The whole text is cleared, whatever lines were shown.");

		int requestCount = host.Provider.Requests.Count;

		controller.HandleTextChanged();
		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(requestCount, host.Provider.Requests);
	}

	[TestMethod]
	public void IsEnabled_True_AsksAtOnce()
	{
		using var host = new Host();
		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		controller.IsEnabled = false;

		host.Provider.Answer = [Hint()];
		controller.IsEnabled = true;

		host.Dispatcher.PumpUntil(() => host.Shown.Count > 0 && host.Shown[^1].Hints.Count == 1);

		Assert.IsTrue(controller.IsEnabled);
	}

	[TestMethod]
	public void ARefreshOfInlayHints_AsksAgain_AndOtherRefreshesAreIgnored()
	{
		using var host = new Host { Visible = new TextRange(0, Source.Length) };
		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.RaiseRefresh(FeatureRefreshKinds.CodeLenses);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests, "A refresh of another feature asks nothing.");

		// The answer covers the visible range, so only a refresh makes the controller ask again.
		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlayHints);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
	}

	[TestMethod]
	public void Dispose_StopsListeningForRefreshes()
	{
		using var host = new Host();
		InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		Assert.AreEqual(1, host.Provider.RefreshSubscriberCount);

		controller.Dispose();

		Assert.AreEqual(0, host.Provider.RefreshSubscriberCount);
	}

	[TestMethod]
	public async Task ResolveAsync_HandsTheHintToTheResolverOfTheProvider()
	{
		using var host = new Host();
		using InlayHintController controller = host.Create();

		InlayHint listed = Hint();
		host.Provider.Tooltip = MarkupContent.FromPlainText("The first parameter.");

		InlayHint resolved = await controller.ResolveAsync(listed, TestContext.CancellationToken);

		Assert.AreSame(listed, Assert.ContainsSingle(host.Provider.Resolved));
		Assert.AreEqual("The first parameter.", resolved.Tooltip!.Value);
		Assert.AreEqual(listed.Offset, resolved.Offset);
	}

	[TestMethod]
	public async Task ResolveAsync_AHintThatCarriesATooltip_IsReturnedWithoutAResolution()
	{
		using var host = new Host();
		using InlayHintController controller = host.Create();

		var hint = new InlayHint(4, "a:") { Tooltip = MarkupContent.FromPlainText("Known.") };

		Assert.AreSame(hint, await controller.ResolveAsync(hint, TestContext.CancellationToken));
		Assert.IsEmpty(host.Provider.Resolved);
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheProviderCannotResolve_ReturnsTheHint()
	{
		using var host = new Host { ProviderResolves = false };
		using InlayHintController controller = host.Create();

		InlayHint hint = Hint();

		Assert.AreSame(hint, await controller.ResolveAsync(hint, TestContext.CancellationToken));
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheHints_AndRetiresTheController()
	{
		using var host = new Host();
		host.Provider.Answer = [Hint()];

		using InlayHintController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.HandleTextChanged();

		controller.HandleDocumentReplaced();
		controller.HandleDocumentReplaced();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[^1].Hints);

		request.Complete([Hint()]);
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(2, host.Shown);
		Assert.AreEqual(0, host.DetachCount);
	}

	[TestMethod]
	public void Dispose_CallsDetachOnce_AndLaterCallsDoNothing()
	{
		using var host = new Host();
		InlayHintController controller = host.Create();

		controller.Dispose();
		controller.Dispose();

		controller.HandleTextChanged();
		controller.HandleViewportChanged();
		controller.HandleDocumentReplaced();

		Assert.AreEqual(1, host.DetachCount);
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var hooks = new InlayHintControllerHooks
		{
			GetText = static () => string.Empty,
			GetVisibleRange = static () => null,
			ShowHints = static (_, _) => { },
		};

		var provider = new ScriptedInlayHintProvider();

		Assert.ThrowsExactly<ArgumentException>(() => new InlayHintController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlayHintController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlayHintController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new InlayHintController(DocumentUri, provider, hooks: null!, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlayHintController(
				DocumentUri,
				provider,

				hooks: new InlayHintControllerHooks
				{
					GetText = null!,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowHints = hooks.ShowHints,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlayHintController(
				DocumentUri,
				provider,

				hooks: new InlayHintControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = null!,
					ShowHints = hooks.ShowHints,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new InlayHintController(
				DocumentUri,
				provider,

				hooks: new InlayHintControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowHints = null!,
				},

				dispatcher
			)
		);

		Exception? offThreadFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new InlayHintController(DocumentUri, provider, hooks, dispatcher).Dispose();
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
		Assert.AreEqual(TimeSpan.FromMilliseconds(300.0), InlayHintControllerOptions.Default.DebounceDelay);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			InlayHintControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class PendingRequest(InlayHintRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<InlayHint>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal InlayHintRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<InlayHint>?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<InlayHint>? hints) => _answer.TrySetResult(hints);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private class ScriptedInlayHintProvider : IInlayHintProvider, IFeatureRefreshSource
	{
		private EventHandler<FeatureRefreshRequestedEventArgs>? _refresh;

		internal List<PendingRequest> Requests { get; } = [];

		internal List<InlayHint> Resolved { get; } = [];

		internal IReadOnlyList<InlayHint>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		internal MarkupContent? Tooltip { get; set; }

		internal int RefreshSubscriberCount => _refresh?.GetInvocationList().Length ?? 0;

		public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested
		{
			add => _refresh += value;
			remove => _refresh -= value;
		}

		internal void RaiseRefresh(FeatureRefreshKinds kind) => _refresh?.Invoke(this, new FeatureRefreshRequestedEventArgs(kind));

		public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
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

		internal Task<InlayHint> ResolveCoreAsync(InlayHint hint)
		{
			Resolved.Add(hint);
			return Task.FromResult(Tooltip is { } tooltip ? new InlayHint(hint.Offset, hint.Label, hint.Kind) { Tooltip = tooltip } : hint);
		}
	}

	private sealed class ResolvingInlayHintProvider : ScriptedInlayHintProvider, IInlayHintResolver
	{
		public Task<InlayHint> ResolveAsync(InlayHint hint, CancellationToken cancellationToken = default) => ResolveCoreAsync(hint);
	}

	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal bool ProviderResolves { get; init; } = true;

		private ScriptedInlayHintProvider? _provider;

		internal ScriptedInlayHintProvider Provider =>
			_provider ??= ProviderResolves ? new ResolvingInlayHintProvider() : new ScriptedInlayHintProvider();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal TextRange? Visible { get; set; } = new TextRange(0, Source.Length);

		internal List<(TextRange Range, IReadOnlyList<InlayHint> Hints)> Shown { get; } = [];

		internal Exception? ShowFailure { get; init; }

		internal int DetachCount { get; private set; }

		internal InlayHintController Create()
		{
			var hooks = new InlayHintControllerHooks
			{
				GetText = () => Text,
				GetVisibleRange = () => Visible,

				ShowHints = (range, hints) =>
				{
					Shown.Add((range, hints));

					if (ShowFailure is { } failure)
						throw failure;
				},

				Detach = () => DetachCount++,
			};

			return new InlayHintController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: InlayHintControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);
		}

		internal PendingRequest StartHeldRequest(InlayHintController controller)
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
