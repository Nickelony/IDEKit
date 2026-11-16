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

	private static readonly TimeSpan s_settleDelay = TimeSpan.FromMilliseconds(500.0);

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

		host.Dispatcher.Advance(s_settleDelay);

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

		host.Dispatcher.Advance(s_settleDelay);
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
		host.Dispatcher.Advance(s_settleDelay);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);
		host.Settle();

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_settleDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1]);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_settleDelay);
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

		host.Provider.RaiseRefresh(FeatureRefreshKinds.InlayHints);
		host.Settle();

		Assert.HasCount(1, host.Provider.Requests);

		host.Provider.RaiseRefresh(FeatureRefreshKinds.CodeLenses);
		host.Dispatcher.PumpUntil(() => host.Provider.Requests.Count == 2);

		controller.Dispose();

		Assert.AreEqual(0, host.Provider.RefreshSubscriberCount);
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
		host.Dispatcher.Advance(s_settleDelay + s_settleDelay);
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
		Assert.AreEqual(TimeSpan.FromMilliseconds(500.0), CodeLensControllerOptions.Default.SettleDelay);
		Assert.AreEqual(4, CodeLensControllerOptions.Default.ResolveParallelism);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CodeLensControllerOptions.Default with
			{
				SettleDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeLensControllerOptions.Default with { ResolveParallelism = 0 });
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

		internal IReadOnlyList<CodeLens>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal Exception? ResolveFailure { get; set; }

		internal bool Hold { get; set; }

		internal int RefreshSubscriberCount => _refresh?.GetInvocationList().Length ?? 0;

		public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested
		{
			add => _refresh += value;
			remove => _refresh -= value;
		}

		internal void RaiseRefresh(FeatureRefreshKinds kind) => _refresh?.Invoke(this, new FeatureRefreshRequestedEventArgs(kind));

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

			CodeLens resolved = new(lens.Range, $"resolved {lens.Range.Offset}", new CodeActionCommand("resolved", "show.references"));

			return ResolveGate is { } gate ? gate.Task.ContinueWith(_ => resolved, TaskScheduler.Default) : Task.FromResult(resolved);
		}
	}

	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal List<IReadOnlyList<CodeLens>> Shown { get; } = [];

		internal List<CodeActionCommand> Run { get; } = [];

		internal Exception? ShowFailure { get; init; }

		internal int DetachCount { get; private set; }

		internal CodeLensController Create()
		{
			var hooks = new CodeLensControllerHooks
			{
				GetText = () => Text,

				ShowLenses = lenses =>
				{
					Shown.Add(lenses);

					if (ShowFailure is { } failure)
						throw failure;
				},

				TryRunAsync = (command, _) =>
				{
					Run.Add(command);
					return Task.FromResult(true);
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
					SettleDelay = s_settleDelay,
				},

				Logger
			);
		}

		internal PendingRequest StartHeldRequest(CodeLensController controller)
		{
			int requestCount = Provider.Requests.Count;

			Provider.Hold = true;
			controller.HandleTextChanged();
			Dispatcher.Advance(s_settleDelay);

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
