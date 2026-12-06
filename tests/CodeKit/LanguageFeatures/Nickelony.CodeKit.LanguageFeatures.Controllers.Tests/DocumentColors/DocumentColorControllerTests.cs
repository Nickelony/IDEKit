using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Testing;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DocumentColorControllerTests
{
	private const string Source = "local c = \"#ff8000\"\nlocal d = \"#00f\"";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("color-test.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(300.0);

	private static DocumentColor Color(int offset = 11, int length = 7) =>
		new(new TextRange(offset, length), RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)));

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_AndShowsTheColors()
	{
		using var host = new Host();
		using DocumentColorController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		DocumentColor color = Color();
		host.Provider.Answer = [color];
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.HasCount(1, host.Provider.Requests);
		Assert.AreEqual(new DocumentColorRequest(DocumentUri, Source), host.Provider.Requests[0].Request);
		Assert.AreEqual(color, Assert.ContainsSingle(host.Shown[0]));
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using DocumentColorController controller = host.Create();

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
		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		host.Text = "changed";
		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([Color()]);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
	}

	[TestMethod]
	public void AColorOutsideTheTextOfTheRequest_IsLeftOut()
	{
		using var host = new Host();
		host.Provider.Answer = [Color(offset: Source.Length + 10), Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(11, Assert.ContainsSingle(host.Shown[0]).Range.Offset);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheShownColors_AndLogsNothing()
	{
		using var host = new Host();
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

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
	public void AnEmptyAnswer_ShowsNoColors()
	{
		using var host = new Host();
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1]);
	}

	[TestMethod]
	public void ARequestThatFails_KeepsTheShownColors_AndIsLogged()
	{
		using var host = new Host();
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1152));

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AThrowingShowHook_IsContainedAndLogged()
	{
		using var host = new Host { ShowFailure = new InvalidOperationException("The editor failed.") };
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1153));
	}

	[TestMethod]
	public void IsEnabled_False_CancelsTheRequestInFlight_ClearsTheColors_AndAsksNothingMore()
	{
		using var host = new Host();
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.IsEnabled = false;

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.IsEmpty(host.Shown[^1]);

		int requestCount = host.Provider.Requests.Count;

		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(requestCount, host.Provider.Requests);
	}

	[TestMethod]
	public void IsEnabled_True_AsksAtOnce()
	{
		using var host = new Host();
		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		controller.IsEnabled = false;

		host.Provider.Answer = [Color()];
		controller.IsEnabled = true;

		host.Dispatcher.PumpUntil(() => host.Shown.Count > 0 && host.Shown[^1].Count == 1);

		Assert.IsTrue(controller.IsEnabled);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheColors_AndRetiresTheController()
	{
		using var host = new Host();
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		controller.HandleDocumentReplaced();
		controller.HandleDocumentReplaced();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[^1]);

		request.Complete([Color()]);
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
		DocumentColorController controller = host.Create();

		controller.Dispose();
		controller.Dispose();

		controller.HandleTextChanged();
		controller.HandleDocumentReplaced();

		Assert.AreEqual(1, host.DetachCount);
	}

	[TestMethod]
	public async Task GetPresentationsAsync_AsksForTheColorOfTheShownText()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			Assert.HasCount(2, presentations);

			ColorPresentationRequest request = Assert.ContainsSingle(host.Provider.PresentationRequests);

			Assert.AreEqual(new TextRange(11, 7), request.Range);
			Assert.AreEqual(Source, request.DocumentText);
			Assert.AreEqual(RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)), request.Color);
		}
	}

	[TestMethod]
	public async Task GetPresentationsAsync_WithAReplacement_AsksForTheReplacementColor()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			var picked = RgbColor.FromArgb(ArgbColor.FromRgb(0, 0, 255));

			await controller.GetPresentationsAsync(Color(), picked, TestContext.CancellationToken);

			Assert.AreEqual(picked, Assert.ContainsSingle(host.Provider.PresentationRequests).Color);
		}
	}

	[TestMethod]
	public async Task GetPresentationsAsync_AfterAnEditOfTheText_AnswersNothing_AndAsksNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			host.Text += "x";

			Assert.IsEmpty(await controller.GetPresentationsAsync(Color(), cancellationToken: TestContext.CancellationToken));
			Assert.IsEmpty(host.Provider.PresentationRequests);
		}
	}

	[TestMethod]
	public async Task GetPresentationsAsync_ForAColorBeyondTheText_OrAProviderWithoutPresentations_AnswersNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			Assert.IsEmpty(
				await controller.GetPresentationsAsync(Color(offset: Source.Length + 5), cancellationToken: TestContext.CancellationToken)
			);

			Assert.IsEmpty(host.Provider.PresentationRequests);
		}

		using var plain = new Host { ProviderPresents = false };
		plain.Provider.Answer = [Color()];

		using DocumentColorController plainController = plain.Create();

		plain.Dispatcher.PumpUntil(() => plain.Shown.Count == 1);

		Assert.IsEmpty(await plainController.GetPresentationsAsync(Color(), cancellationToken: TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task GetPresentationsAsync_ASeparatePresenter_AnswersForAProviderThatCannotPresent()
	{
		var presenter = new SeparatePresenter();
		using var host = new Host { ProviderPresents = false, Presenter = presenter };
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
			Color(),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual("from the presenter", Assert.ContainsSingle(presentations).Label);

		ColorPresentationRequest request = Assert.ContainsSingle(presenter.Requests);

		Assert.AreEqual(new TextRange(11, 7), request.Range);
		Assert.AreEqual(Source, request.DocumentText);
		Assert.AreEqual(DocumentUri, request.DocumentUri);
	}

	[TestMethod]
	public async Task GetPresentationsAsync_ASeparatePresenter_WinsOverAProviderThatPresents()
	{
		var presenter = new SeparatePresenter();
		using var host = new Host { Presenter = presenter };
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
			Color(),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual("from the presenter", Assert.ContainsSingle(presentations).Label);
		Assert.HasCount(1, presenter.Requests);
		Assert.IsEmpty(host.Provider.PresentationRequests, "The color provider presents nothing when the options name a presenter.");
	}

	[TestMethod]
	public async Task GetPresentationsAsync_ASeparatePresenter_StillAnswersNothingAfterAnEditOfTheText()
	{
		var presenter = new SeparatePresenter();
		using var host = new Host { Presenter = presenter };
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Text += "x";

		Assert.IsEmpty(await controller.GetPresentationsAsync(Color(), cancellationToken: TestContext.CancellationToken));
		Assert.IsEmpty(presenter.Requests);
	}

	[TestMethod]
	public async Task TryApplyPresentation_APresentationOfASeparatePresenter_IsHandedToTheHost()
	{
		using var host = new Host { Presenter = new SeparatePresenter() };
		host.Provider.Answer = [Color()];

		using DocumentColorController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
			Color(),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(controller.TryApplyPresentation(presentations[0]));
		Assert.AreEqual("#presented", Assert.ContainsSingle(Assert.ContainsSingle(host.Applied)).NewText);
	}

	[TestMethod]
	public async Task GetPresentationsAsync_WithoutASeparatePresenter_AsksTheColorProviderAsBefore()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			Assert.IsNull(DocumentColorControllerOptions.Default.PresentationProvider);
			Assert.HasCount(2, await controller.GetPresentationsAsync(Color(), cancellationToken: TestContext.CancellationToken));
			Assert.HasCount(1, host.Provider.PresentationRequests);
		}
	}

	[TestMethod]
	public async Task TryApplyPresentation_HandsTheEditsOfThePresentationToTheHost()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			Assert.IsTrue(controller.TryApplyPresentation(presentations[1]));

			IReadOnlyList<TextIncrementalEdit> edits = Assert.ContainsSingle(host.Applied);

			Assert.HasCount(2, edits);
			Assert.AreEqual(presentations[1].TextEdit, edits[0]);
			Assert.AreEqual(presentations[1].AdditionalTextEdits[0], edits[1]);

			Assert.IsFalse(controller.TryApplyPresentation(presentations[1]), "A presentation is spent once its edits are applied.");
			Assert.HasCount(1, host.Applied);
		}
	}

	[TestMethod]
	public void GetPresentationsAsync_CanceledByTheCallerWhileThePresenterRuns_CancelsTheTask()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			using var cancellation = new CancellationTokenSource();
			var provider = (PresentingProvider)host.Provider;

			provider.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			Task<IReadOnlyList<ColorPresentation>> presentations = controller.GetPresentationsAsync(Color(), cancellationToken: cancellation.Token);

			cancellation.Cancel();
			host.Dispatcher.PumpUntil(() => presentations.IsCompleted);

			Assert.IsTrue(presentations.IsCanceled);
			Assert.IsTrue(Assert.ContainsSingle(provider.Tokens).IsCancellationRequested);
		}
	}

	[TestMethod]
	public void GetPresentationsAsync_CanceledBeforeTheCall_CancelsTheTaskAndAsksNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			Task<IReadOnlyList<ColorPresentation>> presentations = controller.GetPresentationsAsync(
				Color(),
				cancellationToken: new CancellationToken(canceled: true)
			);

			Assert.IsTrue(presentations.IsCanceled);
			Assert.IsEmpty(host.Provider.PresentationRequests);
		}
	}

	[TestMethod]
	public void GetPresentationsAsync_DisposedWhileThePresenterRuns_CancelsThePresenterTokenAndAnswersNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using var cancellation = new CancellationTokenSource();
		var provider = (PresentingProvider)host.Provider;

		provider.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<IReadOnlyList<ColorPresentation>> presentations = controller.GetPresentationsAsync(Color(), cancellationToken: cancellation.Token);

		controller.Dispose();
		host.Dispatcher.PumpUntil(() => presentations.IsCompleted);

		Assert.IsTrue(Assert.ContainsSingle(provider.Tokens).IsCancellationRequested);
		Assert.IsTrue(presentations.IsCompletedSuccessfully);
		Assert.IsEmpty(presentations.Result);
		Assert.IsFalse(cancellation.IsCancellationRequested);
	}

	[TestMethod]
	public void GetPresentationsAsync_DisposedWhileAPresenterThatIgnoresItsTokenRuns_AnswersNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		var answerGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var provider = (PresentingProvider)host.Provider;

		provider.BeforeAnswer = _ => answerGate.Task;

		Task<IReadOnlyList<ColorPresentation>> presentations = controller.GetPresentationsAsync(
			Color(),
			cancellationToken: TestContext.CancellationToken
		);

		controller.Dispose();
		answerGate.SetResult();
		host.Dispatcher.PumpUntil(() => presentations.IsCompleted);

		Assert.IsTrue(presentations.IsCompletedSuccessfully);
		Assert.IsEmpty(presentations.Result, "A disposed controller applies no presentation, so it offers none.");
	}

	[TestMethod]
	public void GetPresentationsAsync_RetiredWhileThePresenterRuns_AnswersNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			var answerGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var provider = (PresentingProvider)host.Provider;

			provider.BeforeAnswer = _ => answerGate.Task;

			Task<IReadOnlyList<ColorPresentation>> presentations = controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			controller.HandleDocumentReplaced();
			answerGate.SetResult();
			host.Dispatcher.PumpUntil(() => presentations.IsCompleted);

			Assert.IsTrue(presentations.IsCompletedSuccessfully);
			Assert.IsEmpty(presentations.Result, "A retired controller applies no presentation, so it offers none.");
		}
	}

	[TestMethod]
	public async Task TryApplyPresentation_AnOlderQueryThatFinishesLast_DoesNotReplaceTheNewerOne()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			var olderGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var provider = (PresentingProvider)host.Provider;

			provider.BeforeAnswer = request => request.Color == RgbColor.FromArgb(ArgbColor.FromRgb(0, 0, 255)) ? Task.CompletedTask : olderGate.Task;

			Task<IReadOnlyList<ColorPresentation>> older = controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			IReadOnlyList<ColorPresentation> newer = await controller.GetPresentationsAsync(
				Color(),
				RgbColor.FromArgb(ArgbColor.FromRgb(0, 0, 255)),
				TestContext.CancellationToken
			);

			olderGate.SetResult();

			// The older call resumes on the dispatcher of the controller, so the test pumps it.
			host.Dispatcher.PumpUntil(() => older.IsCompleted);

			IReadOnlyList<ColorPresentation> olderPresentations = await older;

			Assert.IsFalse(controller.TryApplyPresentation(olderPresentations[0]), "The older query finished last and is not the latest.");
			Assert.IsTrue(controller.TryApplyPresentation(newer[0]));
		}
	}

	[TestMethod]
	public async Task TryApplyPresentation_AfterAnEditOfTheText_AppliesNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			host.Text = "local c = 1";

			Assert.IsFalse(controller.TryApplyPresentation(presentations[0]));
			Assert.IsEmpty(host.Applied);
		}
	}

	[TestMethod]
	public async Task TryApplyPresentation_OnlyAppliesAPresentationOfTheLatestQuery()
	{
		using Host host = ShownHost(out DocumentColorController controller);

		using (controller)
		{
			IReadOnlyList<ColorPresentation> first = await controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			await controller.GetPresentationsAsync(Color(), cancellationToken: TestContext.CancellationToken);

			Assert.IsFalse(controller.TryApplyPresentation(first[0]));
			Assert.IsFalse(controller.TryApplyPresentation(new ColorPresentation("foreign", new TextIncrementalEdit(new TextRange(0, 0), "x"))));
			Assert.IsEmpty(host.Applied);
		}
	}

	[TestMethod]
	public async Task TryApplyPresentation_WithoutAnApplyHook_AppliesNothing()
	{
		using Host host = ShownHost(out DocumentColorController controller, applies: false);

		using (controller)
		{
			IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			Assert.IsFalse(controller.TryApplyPresentation(presentations[0]));
		}
	}

	[TestMethod]
	public async Task TryApplyPresentation_WhenTheHostThrows_ReportsFalse_AndLogsTheFailure()
	{
		using Host host = ShownHost(out DocumentColorController controller);
		host.ApplyFailure = new InvalidOperationException("The edits overlap.");

		using (controller)
		{
			IReadOnlyList<ColorPresentation> presentations = await controller.GetPresentationsAsync(
				Color(),
				cancellationToken: TestContext.CancellationToken
			);

			Assert.IsFalse(controller.TryApplyPresentation(presentations[0]));
			Assert.IsTrue(host.Logger.Entries.Any(entry => entry.EventId.Id == 1153));
		}
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		var hooks = new DocumentColorControllerHooks { GetText = static () => string.Empty, ShowColors = static _ => { } };
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentException>(() =>
			new DocumentColorController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentColorController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentColorController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentColorController(DocumentUri, provider, hooks: null!, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentColorController(
				DocumentUri,
				provider,
				hooks: new DocumentColorControllerHooks { GetText = null!, ShowColors = hooks.ShowColors },
				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentColorController(
				DocumentUri,
				provider,
				hooks: new DocumentColorControllerHooks { GetText = hooks.GetText, ShowColors = null! },
				dispatcher
			)
		);

		Exception? offThreadFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new DocumentColorController(DocumentUri, provider, hooks, dispatcher).Dispose();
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
		Assert.AreEqual(TimeSpan.FromMilliseconds(300.0), DocumentColorControllerOptions.Default.DebounceDelay);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			DocumentColorControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);
	}

	public TestContext TestContext { get; set; } = null!;

	// A controller whose first answer is on show, so a color of that answer can be presented.
	private static Host ShownHost(out DocumentColorController controller, bool applies = true)
	{
		var host = new Host { Applies = applies };
		host.Provider.Answer = [Color()];

		controller = host.Create();
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		return host;
	}

	private sealed class PendingRequest(DocumentColorRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<DocumentColor>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal DocumentColorRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<DocumentColor>?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<DocumentColor>? colors) => _answer.TrySetResult(colors);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private class ScriptedProvider : IDocumentColorProvider
	{
		internal List<PendingRequest> Requests { get; } = [];

		internal List<ColorPresentationRequest> PresentationRequests { get; } = [];

		internal IReadOnlyList<DocumentColor>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal bool Hold { get; set; }

		public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default)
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

		internal IReadOnlyList<ColorPresentation> Present(ColorPresentationRequest request)
		{
			PresentationRequests.Add(request);

			return
			[
				new ColorPresentation("#ff8000", new TextIncrementalEdit(request.Range, "#ff8000")),

				new ColorPresentation("rgb(255, 128, 0)", new TextIncrementalEdit(request.Range, "rgb(255, 128, 0)"))
				{
					AdditionalTextEdits = [new TextIncrementalEdit(new TextRange(0, 0), "-- \n")],
				},
			];
		}
	}

	private sealed class PresentingProvider : ScriptedProvider, IColorPresentationProvider
	{
		internal Func<ColorPresentationRequest, Task>? BeforeAnswer { get; set; }

		internal List<CancellationToken> Tokens { get; } = [];

		// An answer that waits until the test completes it, and stops when its token is canceled, as a server request does.
		internal TaskCompletionSource? Gate { get; set; }

		public async Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
			ColorPresentationRequest request,
			CancellationToken cancellationToken = default
		)
		{
			Tokens.Add(cancellationToken);

			if (BeforeAnswer is { } before)
				await before(request).ConfigureAwait(true);

			if (Gate is { } gate)
				await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(true);

			return Present(request);
		}
	}

	// A presenter that the host keeps apart from its color provider, as a host with separate slots does.
	private sealed class SeparatePresenter : IColorPresentationProvider
	{
		internal List<ColorPresentationRequest> Requests { get; } = [];

		public Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
			ColorPresentationRequest request,
			CancellationToken cancellationToken = default
		)
		{
			Requests.Add(request);

			return Task.FromResult<IReadOnlyList<ColorPresentation>>([
				new ColorPresentation("from the presenter", new TextIncrementalEdit(request.Range, "#presented")),
			]);
		}
	}

	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal bool ProviderPresents { get; init; } = true;

		internal IColorPresentationProvider? Presenter { get; init; }

		internal bool Applies { get; init; } = true;

		private ScriptedProvider? _provider;

		internal ScriptedProvider Provider => _provider ??= ProviderPresents ? new PresentingProvider() : new ScriptedProvider();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal List<IReadOnlyList<DocumentColor>> Shown { get; } = [];

		internal List<IReadOnlyList<TextIncrementalEdit>> Applied { get; } = [];

		internal Exception? ShowFailure { get; init; }

		internal Exception? ApplyFailure { get; set; }

		internal int DetachCount { get; private set; }

		internal DocumentColorController Create()
		{
			var hooks = new DocumentColorControllerHooks
			{
				GetText = () => Text,

				ShowColors = colors =>
				{
					Shown.Add(colors);

					if (ShowFailure is { } failure)
						throw failure;
				},

				ApplyEdits = Applies
					? edits =>
					{
						if (ApplyFailure is { } failure)
							throw failure;

						Applied.Add(edits);
					}
					: null,

				Detach = () => DetachCount++,
			};

			return new DocumentColorController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: DocumentColorControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
					PresentationProvider = Presenter,
				},

				Logger
			);
		}

		internal PendingRequest StartHeldRequest(DocumentColorController controller)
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
