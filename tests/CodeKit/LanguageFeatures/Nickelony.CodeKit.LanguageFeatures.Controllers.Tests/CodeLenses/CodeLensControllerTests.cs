using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class CodeLensControllerTests
{
	private const string Source = "local function a() end\nprint(a)";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("lens-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(500.0);

	private static CodeLens Titled(int offset = 15, string title = "1 reference") =>
		new(new TextRange(offset, 0), title, new CodeActionCommand(title, "show.references", [offset]));

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_AndShowsTheLenses()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		CodeLens lens = Titled();
		host.Provider.Answer = [lens];
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(new CodeLensRequest(DocumentUri, Source), host.Provider.Requests[0].Request);
		Assert.AreSame(lens, Assert.ContainsSingle(host.Shown[0]));
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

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
	public void AnswerArrivingAfterAnEdit_IsDropped_AndALensOutsideTheTextIsLeftOut()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		host.Text = "changed";
		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([Titled()]);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);

		host.Provider.Hold = false;
		host.Provider.Answer = [Titled(offset: 500), Titled(offset: 2)];

		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count > shownCount);

		Assert.AreEqual(2, Assert.ContainsSingle(host.Shown[^1]).Range.Offset);
	}

	[TestMethod]
	public void ALensListedWithoutText_IsShownAtOnce_AndShownAgainWhenItsTextArrives()
	{
		using var host = new Host();
		var unresolved = new CodeLens(new TextRange(15, 0));

		host.Provider.Answer = [unresolved, Titled(offset: 23, title: "known")];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count >= 2 && host.Shown[^1].All(lens => lens.Title is not null));

		Assert.AreSame(unresolved, host.Shown[0][0]);
		Assert.AreEqual("resolved 15", host.Shown[^1][0].Title);
		Assert.AreEqual("known", host.Shown[^1][1].Title);
		Assert.AreSame(unresolved, Assert.ContainsSingle(host.Provider.Resolved), "Only the lens without text is resolved.");
	}

	[TestMethod]
	public void ALensListedWithACommandAndNoTitle_ShowsTheTitleOfItsCommand_AndIsNeverResolved()
	{
		using var host = new Host();
		var lens = new CodeLens(new TextRange(15, 0), command: new CodeActionCommand("2 references", "show.references", [15]));

		host.Provider.Answer = [lens];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count >= 1);
		host.Dispatcher.Advance(s_debounceDelay);

		Assert.AreSame(lens, Assert.ContainsSingle(host.Shown[^1]));
		Assert.AreEqual("2 references", lens.Title);
		Assert.IsEmpty(host.Provider.Resolved);
	}

	[TestMethod]
	public void TheShownRange_IsReadBeforeTheShow_BecauseTheShowInvalidatesTheLayoutOfTheEditor()
	{
		using var host = new Host();
		var unresolved = new CodeLens(new TextRange(15, 0));

		host.Provider.Answer = [unresolved];

		// The editor has no valid layout once the lenses are shown, until it measures again and reports a viewport change.
		host.VisibleRange = () => host.Shown.Count > 0 ? null : new TextRange(0, host.Text.Length);

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count >= 2 && host.Shown[^1].All(lens => lens.Title is not null));

		Assert.AreSame(unresolved, Assert.ContainsSingle(host.Provider.Resolved));
	}

	[TestMethod]
	public void OnlyTheLensesInTheShownRange_AreResolved_OnOpenAndAfterEachEdit()
	{
		using var host = new Host();

		host.Text = new string('x', 5000);

		// Five hundred lenses without text, ten characters apart, of which the editor shows the first twenty-one.
		host.Provider.Answer = [.. Enumerable.Range(0, 500).Select(index => new CodeLens(new TextRange(index * 10, 0)))];
		host.VisibleRange = () => new TextRange(0, 200);

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count > 0 && host.Shown[^1].Count(lens => lens.Title is not null) == 21);

		Assert.HasCount(21, host.Provider.Resolved);
		Assert.IsTrue(host.Provider.Resolved.All(lens => lens.Range.Offset <= 200), "A lens below the shown range was resolved.");

		int showsAfterOpen = host.Shown.Count;

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count > showsAfterOpen && host.Shown[^1].Count(lens => lens.Title is not null) == 21);

		Assert.HasCount(42, host.Provider.Resolved);
	}

	[TestMethod]
	public void TheResolvedLensesOfOneBatch_AreShownTogether_NotOncePerLens()
	{
		using var host = new Host();

		host.Provider.ResolveGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Provider.Answer = [.. Enumerable.Range(0, 20).Select(index => new CodeLens(new TextRange(index, 0)))];
		host.Text = new string('x', 100);

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1 && host.Provider.Resolved.Count == 4);

		// The dispatcher is not pumped while the pool threads resolve, and each resolved lens queues one result, so the pump runs again only
		// once every result of the batch is queued.
		host.Provider.ResolveGate.SetResult();

		Assert.IsTrue(
			SpinWait.SpinUntil(() => host.Dispatcher.QueuedCount == 20, TestPolling.DefaultTimeout),
			"The results of the batch were not all queued."
		);

		host.Dispatcher.PumpUntilIdle();

		Assert.HasCount(2, host.Shown);
		Assert.IsTrue(host.Shown[1].All(lens => lens.Title is not null));
	}

	[TestMethod]
	public void HandleViewportChanged_ResolvesTheLensesThatScrolledIntoView_AfterTheDebounceDelay_AndNoLensTwice()
	{
		using var host = new Host();

		host.Text = new string('x', 5000);
		host.Provider.Answer = [.. Enumerable.Range(0, 500).Select(index => new CodeLens(new TextRange(index * 10, 0)))];
		host.VisibleRange = () => new TextRange(0, 50);

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.Resolved.Count == 6);
		host.Settle();

		host.VisibleRange = () => new TextRange(1000, 100);

		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay - TimeSpan.FromMilliseconds(1.0));
		host.Settle();

		Assert.HasCount(6, host.Provider.Resolved);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));
		host.Dispatcher.PumpUntil(() => host.Provider.Resolved.Count == 17);

		// Scrolling back to the first lenses asks about none of them again.
		host.VisibleRange = () => new TextRange(0, 1100);

		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.Resolved.Count == 111);
		host.Settle();

		Assert.HasCount(111, host.Provider.Resolved);
		Assert.AreEqual(111, host.Provider.Resolved.Select(lens => lens.Range.Offset).Distinct().Count());
	}

	[TestMethod]
	public void ALensThatStaysWithoutText_IsAskedAboutOnce()
	{
		using var host = new Host();

		host.Provider.ResolveKeepsLens = true;
		host.Provider.Answer = [new CodeLens(new TextRange(15, 0))];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.Resolved.Count == 1);

		controller.HandleViewportChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Settle();

		Assert.HasCount(1, host.Provider.Resolved);
		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AViewportThatShowsNothing_ResolvesNothing_AndAnEditDropsTheScheduledResolve()
	{
		using var host = new Host();

		host.Provider.Answer = [new CodeLens(new TextRange(15, 0))];
		host.VisibleRange = () => null;

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);
		host.Settle();

		Assert.IsEmpty(host.Provider.Resolved);

		host.VisibleRange = () => new TextRange(0, 100);

		controller.HandleViewportChanged();
		controller.HandleTextChanged();

		// The edit retires the list the scrolling asked about, so the resolve that the scroll armed does not run for it.
		host.Dispatcher.Advance(s_debounceDelay - TimeSpan.FromMilliseconds(1.0));
		host.Settle();

		Assert.IsEmpty(host.Provider.Resolved);
	}

	[TestMethod]
	public async Task RunAsync_ALensOutsideTheShownRange_IsResolvedBeforeItRuns()
	{
		using var host = new Host();

		host.Provider.Answer = [new CodeLens(new TextRange(15, 0))];
		host.VisibleRange = () => null;

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.IsEmpty(host.Provider.Resolved);
		Assert.IsTrue(await controller.RunAsync(host.Shown[0][0], TestContext.CancellationToken));
		Assert.HasCount(1, host.Provider.Resolved);
		Assert.AreEqual("show.references", Assert.ContainsSingle(host.Run).Name);
	}

	[TestMethod]
	public void AnEditWhileALensIsResolved_CancelsTheResolveCall()
	{
		using var host = new Host();

		host.Provider.ResolveGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Provider.Answer = [new CodeLens(new TextRange(15, 0))];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.ResolveTokens.Count == 1);

		Assert.IsFalse(host.Provider.ResolveTokens[0].IsCancellationRequested);

		controller.HandleTextChanged();

		// The answer for the old text is dropped, so the resolve call that still runs for it has no use.
		Assert.IsTrue(host.Provider.ResolveTokens[0].IsCancellationRequested);

		host.Provider.ResolveGate.SetResult();
	}

	[TestMethod]
	public void ALensThatFailsToResolve_KeepsTheRest_AndIsLogged()
	{
		using var host = new Host();

		host.Provider.ResolveFailure = new InvalidOperationException("The server failed.");
		host.Provider.Answer = [new CodeLens(new TextRange(15, 0))];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1132));

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheShownLenses_AnEmptyAnswerRemovesThem_AndARequestThatFailsIsLogged()
	{
		using var host = new Host();
		host.Provider.Answer = [Titled()];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = null;
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
		host.Settle();

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1]);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1130));
	}

	[TestMethod]
	public void AThrowingShowHook_IsContainedAndLogged()
	{
		using var host = new Host { ShowFailure = new InvalidOperationException("The editor failed.") };
		host.Provider.Answer = [Titled()];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1131));
	}

	[TestMethod]
	public void ARefreshOfCodeLenses_AsksAgain_AndOtherRefreshesAreIgnored()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		host.Provider.RaiseRefresh(FeatureRefreshKind.InlayHints);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests);

		host.Provider.RaiseRefresh(FeatureRefreshKind.CodeLenses);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);

		controller.Dispose();

		Assert.AreEqual(0, host.Provider.RefreshSubscriberCount);
	}

	[TestMethod]
	public void IsEnabled_DefaultsToTrue()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		Assert.IsTrue(controller.IsEnabled);
	}

	[TestMethod]
	public void IsEnabled_False_CancelsTheRequestInFlight_ClearsTheLenses_AndAsksNothingMore()
	{
		using var host = new Host();
		host.Provider.Answer = [Titled()];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.IsEnabled = false;

		Assert.IsFalse(controller.IsEnabled);
		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.IsEmpty(host.Shown[^1]);

		int requestCount = host.Provider.Requests.Count;
		int shownCount = host.Shown.Count;

		request.Complete([Titled()]);
		controller.HandleTextChanged();
		controller.HandleViewportChanged();
		host.Provider.RaiseRefresh(FeatureRefreshKind.CodeLenses);
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(requestCount, host.Provider.Requests);
		Assert.HasCount(shownCount, host.Shown, "The answer that was in flight is dropped, and nothing is shown while the lenses are off.");
	}

	[TestMethod]
	public void IsEnabled_False_CancelsTheResolveCallsInFlight()
	{
		using var host = new Host();

		host.Provider.ResolveGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Provider.Answer = [new CodeLens(new TextRange(15, 0))];

		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Provider.ResolveTokens.Count == 1);

		controller.IsEnabled = false;

		Assert.IsTrue(host.Provider.ResolveTokens[0].IsCancellationRequested);

		host.Provider.ResolveGate.SetResult();
		host.Settle();

		Assert.IsEmpty(host.Shown[^1], "A lens that resolves after the lenses were turned off is not shown.");
	}

	[TestMethod]
	public void IsEnabled_True_AsksAtOnce()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		controller.IsEnabled = false;

		int requestCount = host.Provider.Requests.Count;

		host.Provider.Answer = [Titled()];
		controller.IsEnabled = true;

		host.Dispatcher.PumpUntil(() => host.Shown.Count > 0 && host.Shown[^1].Count == 1);

		Assert.IsTrue(controller.IsEnabled);
		Assert.HasCount(requestCount + 1, host.Provider.Requests);
	}

	[TestMethod]
	public void IsEnabled_TurnedOffAndOn_AsksAgainForTheTextThatIsThereNow()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		controller.IsEnabled = false;

		host.Text = "changed while off";
		controller.HandleTextChanged();

		controller.IsEnabled = true;
		host.Dispatcher.PumpUntil(() => host.Provider.Requests[^1].Request.DocumentText == "changed while off");

		Assert.AreEqual("changed while off", host.Provider.Requests[^1].Request.DocumentText);
	}

	[TestMethod]
	public void IsEnabled_AssignedTheValueItHas_DoesNothing()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		int requestCount = host.Provider.Requests.Count;
		int shownCount = host.Shown.Count;

		controller.IsEnabled = true;
		host.Settle();

		Assert.HasCount(requestCount, host.Provider.Requests);
		Assert.HasCount(shownCount, host.Shown);

		controller.IsEnabled = false;
		controller.IsEnabled = false;

		Assert.HasCount(shownCount + 1, host.Shown, "Only the first assignment clears the lenses.");
	}

	[TestMethod]
	public void IsEnabled_AfterTheDocumentWasReplacedOrTheControllerDisposed_ChangesNothing()
	{
		using var host = new Host();
		host.Provider.Answer = [Titled()];

		using CodeLensController replaced = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		replaced.HandleDocumentReplaced();

		int shownCount = host.Shown.Count;
		int requestCount = host.Provider.Requests.Count;

		replaced.IsEnabled = false;
		replaced.IsEnabled = true;
		host.Settle();

		Assert.IsTrue(replaced.IsEnabled);
		Assert.HasCount(shownCount, host.Shown);
		Assert.HasCount(requestCount, host.Provider.Requests);

		using var otherHost = new Host();
		CodeLensController disposed = otherHost.Create();

		otherHost.Dispatcher.PumpUntilIdle();
		disposed.Dispose();

		int otherShownCount = otherHost.Shown.Count;

		disposed.IsEnabled = false;

		Assert.IsTrue(disposed.IsEnabled);
		Assert.HasCount(otherShownCount, otherHost.Shown);
	}

	[TestMethod]
	public void IsEnabled_FromAnotherThread_Throws()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();

		Exception? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				controller.IsEnabled = false;
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		});

		thread.Start();
		thread.Join();

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
		Assert.IsTrue(controller.IsEnabled);
	}

	[TestMethod]
	public async Task RunAsync_WorksWhileTheLensesAreOff()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		controller.IsEnabled = false;

		CodeLens lens = Titled();

		Assert.IsTrue(await controller.RunAsync(lens, TestContext.CancellationToken));
		Assert.AreSame(lens.Command, Assert.ContainsSingle(host.Run));
	}

	[TestMethod]
	public async Task RunAsync_HandsTheCommandOfALensToTheHost()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		CodeLens lens = Titled();

		Assert.IsTrue(await controller.RunAsync(lens, TestContext.CancellationToken));
		Assert.AreSame(lens.Command, Assert.ContainsSingle(host.Run));
	}

	[TestMethod]
	public async Task RunAsync_ALensWithoutTextIsResolvedFirst_AndALensWithoutACommandRunsNothing()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		var unresolved = new CodeLens(new TextRange(15, 0));

		Assert.IsTrue(await controller.RunAsync(unresolved, TestContext.CancellationToken));
		Assert.AreSame(unresolved, Assert.ContainsSingle(host.Provider.Resolved));
		Assert.AreEqual("show.references", Assert.ContainsSingle(host.Run).Name);

		Assert.IsFalse(await controller.RunAsync(new CodeLens(new TextRange(0, 0), "just text"), TestContext.CancellationToken));
		Assert.HasCount(1, host.Run);
	}

	[TestMethod]
	public void RunAsync_CanceledByTheCallerWhileTheHostRuns_CancelsTheTask()
	{
		using var host = new Host { RunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
		using CodeLensController controller = host.Create();
		using var cancellation = new CancellationTokenSource();

		Task<bool> run = controller.RunAsync(Titled(), cancellation.Token);

		cancellation.Cancel();
		host.Dispatcher.PumpUntil(() => run.IsCompleted);

		Assert.IsTrue(run.IsCanceled);
		Assert.IsTrue(Assert.ContainsSingle(host.RunTokens).IsCancellationRequested);
	}

	[TestMethod]
	public void RunAsync_CanceledByTheCallerWhileTheLensResolves_CancelsTheTask()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();
		using var cancellation = new CancellationTokenSource();

		host.Provider.ResolveGate = new TaskCompletionSource();
		host.Provider.ResolveObservesToken = true;

		Task<bool> run = controller.RunAsync(new CodeLens(new TextRange(15, 0)), cancellation.Token);

		cancellation.Cancel();
		host.Dispatcher.PumpUntil(() => run.IsCompleted);

		Assert.IsTrue(run.IsCanceled);
		Assert.IsTrue(Assert.ContainsSingle(host.Provider.ResolveTokens).IsCancellationRequested);
		Assert.IsEmpty(host.Run);
	}

	[TestMethod]
	public void RunAsync_CanceledBeforeTheCall_CancelsTheTaskAndResolvesAndRunsNothing()
	{
		using var host = new Host();
		using CodeLensController controller = host.Create();

		Task<bool> run = controller.RunAsync(new CodeLens(new TextRange(15, 0)), new CancellationToken(canceled: true));

		Assert.IsTrue(run.IsCanceled);
		Assert.IsEmpty(host.Provider.Resolved);
		Assert.IsEmpty(host.Run);
	}

	[TestMethod]
	public void RunAsync_DisposedWhileTheHostRuns_CancelsTheHostTokenAndReportsFalse()
	{
		using var host = new Host { RunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
		CodeLensController controller = host.Create();
		using var cancellation = new CancellationTokenSource();

		Task<bool> run = controller.RunAsync(Titled(), cancellation.Token);

		controller.Dispose();
		host.Dispatcher.PumpUntil(() => run.IsCompleted);

		Assert.IsTrue(Assert.ContainsSingle(host.RunTokens).IsCancellationRequested);
		Assert.IsTrue(run.IsCompletedSuccessfully);
		Assert.IsFalse(run.Result);
		Assert.IsFalse(cancellation.IsCancellationRequested);
	}

	[TestMethod]
	public void RunAsync_DisposedWhileTheLensResolves_CancelsTheResolveAndReportsFalse()
	{
		using var host = new Host();
		CodeLensController controller = host.Create();

		host.Provider.ResolveGate = new TaskCompletionSource();
		host.Provider.ResolveObservesToken = true;

		Task<bool> run = controller.RunAsync(new CodeLens(new TextRange(15, 0)), TestContext.CancellationToken);

		controller.Dispose();
		host.Dispatcher.PumpUntil(() => run.IsCompleted);

		Assert.IsTrue(Assert.ContainsSingle(host.Provider.ResolveTokens).IsCancellationRequested);
		Assert.IsTrue(run.IsCompletedSuccessfully);
		Assert.IsFalse(run.Result);
		Assert.IsEmpty(host.Run);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheLenses_RetiresTheController_AndDisposeDetachesOnce()
	{
		using var host = new Host();
		host.Provider.Answer = [Titled()];

		CodeLensController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		controller.HandleDocumentReplaced();
		controller.HandleDocumentReplaced();

		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[^1]);

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(2, host.Shown);
		Assert.AreEqual(0, host.DetachCount);

		controller.Dispose();
		controller.Dispose();

		Assert.AreEqual(1, host.DetachCount);
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var hooks = new CodeLensControllerHooks
		{
			GetText = static () => string.Empty,
			GetVisibleRange = static () => null,
			ShowLenses = static _ => { },
			TryRunAsync = static (_, _) => Task.FromResult(true),
		};

		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentException>(() => new CodeLensController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CodeLensController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CodeLensController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CodeLensController(DocumentUri, provider, hooks: null!, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeLensController(
				DocumentUri,
				provider,

				hooks: new CodeLensControllerHooks
				{
					GetText = null!,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowLenses = hooks.ShowLenses,
					TryRunAsync = hooks.TryRunAsync,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeLensController(
				DocumentUri,
				provider,

				hooks: new CodeLensControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = null!,
					ShowLenses = hooks.ShowLenses,
					TryRunAsync = hooks.TryRunAsync,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeLensController(
				DocumentUri,
				provider,

				hooks: new CodeLensControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowLenses = null!,
					TryRunAsync = hooks.TryRunAsync,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeLensController(
				DocumentUri,
				provider,

				hooks: new CodeLensControllerHooks
				{
					GetText = hooks.GetText,
					GetVisibleRange = hooks.GetVisibleRange,
					ShowLenses = hooks.ShowLenses,
					TryRunAsync = null!,
				},

				dispatcher
			)
		);
	}

	[TestMethod]
	public void Options_DefaultsAndValidation()
	{
		Assert.AreEqual(TimeSpan.FromMilliseconds(500.0), CodeLensControllerOptions.Default.DebounceDelay);
		Assert.AreEqual(4, CodeLensControllerOptions.Default.MaxConcurrentResolves);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CodeLensControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeLensControllerOptions.Default with { MaxConcurrentResolves = 0 });
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class PendingRequest(CodeLensRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<CodeLens>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal CodeLensRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<CodeLens>?> Answer => _answer.Task;

		internal void Complete(IReadOnlyList<CodeLens>? lenses) => _answer.TrySetResult(lenses);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private class ScriptedProvider : ICodeLensProvider, ICodeLensResolver, IFeatureRefreshSource
	{
		private EventHandler<FeatureRefreshRequestedEventArgs>? _refresh;

		internal List<PendingRequest> Requests { get; } = [];

		internal List<CodeLens> Resolved { get; } = [];

		internal List<CancellationToken> ResolveTokens { get; } = [];

		internal TaskCompletionSource? ResolveGate { get; set; }

		// Whether a resolve call that waits for its gate stops when its token is canceled, as a server request does.
		internal bool ResolveObservesToken { get; set; }

		internal IReadOnlyList<CodeLens>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal Exception? ResolveFailure { get; set; }

		internal bool Hold { get; set; }

		// Whether a resolve call answers the lens it was given, as a server does for a lens it cannot resolve.
		internal bool ResolveKeepsLens { get; set; }

		internal int RefreshSubscriberCount => _refresh?.GetInvocationList().Length ?? 0;

		public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested
		{
			add => _refresh += value;
			remove => _refresh -= value;
		}

		internal void RaiseRefresh(FeatureRefreshKind kind) => _refresh?.Invoke(this, new FeatureRefreshRequestedEventArgs(kind));

		public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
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

		public Task<CodeLens> ResolveAsync(CodeLens lens, CancellationToken cancellationToken = default)
		{
			lock (Resolved)
			{
				Resolved.Add(lens);
				ResolveTokens.Add(cancellationToken);
			}

			if (ResolveFailure is { } failure)
				return Task.FromException<CodeLens>(failure);

			if (ResolveKeepsLens)
				return Task.FromResult(lens);

			CodeLens resolved = new(lens.Range, $"resolved {lens.Range.Offset}", new CodeActionCommand("resolved", "show.references"));

			if (ResolveGate is not { } gate)
				return Task.FromResult(resolved);

			if (ResolveObservesToken)
				return ResolveObservingAsync(gate.Task, resolved, cancellationToken);

			return gate.Task.ContinueWith(_ => resolved, TaskScheduler.Default);
		}

		private static async Task<CodeLens> ResolveObservingAsync(Task gate, CodeLens resolved, CancellationToken cancellationToken)
		{
			await gate.WaitAsync(cancellationToken).ConfigureAwait(true);

			return resolved;
		}
	}

	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		// The range the editor shows; a test that scrolls replaces it, and the default shows the whole text.
		internal Func<TextRange?>? VisibleRange { get; set; }

		internal List<IReadOnlyList<CodeLens>> Shown { get; } = [];

		internal List<CodeActionCommand> Run { get; } = [];

		internal List<CancellationToken> RunTokens { get; } = [];

		// A host run that waits until the test completes it, and stops when its token is canceled.
		internal TaskCompletionSource? RunGate { get; set; }

		internal Exception? ShowFailure { get; init; }

		internal int DetachCount { get; private set; }

		internal CodeLensController Create()
		{
			var hooks = new CodeLensControllerHooks
			{
				GetText = () => Text,
				GetVisibleRange = () => VisibleRange is { } visibleRange ? visibleRange() : new TextRange(0, Text.Length),

				ShowLenses = lenses =>
				{
					Shown.Add(lenses);

					if (ShowFailure is { } failure)
						throw failure;
				},

				TryRunAsync = async (command, token) =>
				{
					Run.Add(command);
					RunTokens.Add(token);

					if (RunGate is { } gate)
						await gate.Task.WaitAsync(token).ConfigureAwait(true);

					return true;
				},

				Detach = () => DetachCount++,
			};

			return new CodeLensController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: CodeLensControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);
		}

		internal PendingRequest StartHeldRequest(CodeLensController controller)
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
