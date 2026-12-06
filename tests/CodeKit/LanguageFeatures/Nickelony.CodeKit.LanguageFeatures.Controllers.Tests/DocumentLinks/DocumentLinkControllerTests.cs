using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DocumentLinkControllerTests
{
	private const string Source = "local util = require('lib.util')";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("link-test.lua");
	private static readonly DocumentUri s_target = TestDocumentUris.Of("lib/util.lua");

	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(500.0);

	private static DocumentLink LinkWithATarget() => new(new TextRange(22, 8), s_target);

	[TestMethod]
	public void Creation_AsksOnceOnTheNextDispatcherTurn_AndShowsTheLinks()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		Assert.IsEmpty(host.Provider.Requests);

		DocumentLink link = LinkWithATarget();
		host.Provider.Answer = [link];
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.HasCount(1, host.Provider.Requests);
		Assert.AreEqual(new DocumentLinkRequest(DocumentUri, Source), host.Provider.Requests[0].Request);
		Assert.AreSame(link, Assert.ContainsSingle(host.Shown[0]));
	}

	[TestMethod]
	public void HandleTextChanged_RepeatedEdits_AskOnceAfterTheTextSettles()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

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
		Assert.AreEqual(Source + "xxxxx", host.Provider.Requests[1].Request.DocumentText);
	}

	[TestMethod]
	public void AnswerArrivingAfterAnEdit_IsDropped_AndItsTokenIsCanceled()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		// The edit lands while the request is in flight: its ranges describe text that is gone.
		host.Text = "changed";
		controller.HandleTextChanged();

		Assert.IsTrue(request.Token.IsCancellationRequested);

		request.Complete([LinkWithATarget()]);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
	}

	[TestMethod]
	public void ALinkOutsideTheTextOfTheRequest_IsLeftOut()
	{
		using var host = new Host();
		host.Provider.Answer = [new DocumentLink(new TextRange(30, 20), s_target), LinkWithATarget()];

		using DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		Assert.AreEqual(new TextRange(22, 8), Assert.ContainsSingle(host.Shown[0]).Range);
	}

	[TestMethod]
	public void AnEmptyAnswer_ShowsNoLinks()
	{
		using var host = new Host();
		host.Provider.Answer = [LinkWithATarget()];

		using DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Answer = [];
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Shown.Count == 2);

		Assert.IsEmpty(host.Shown[1]);
	}

	[TestMethod]
	public void AnAnswerOfNull_KeepsTheShownLinks_AndLogsNothing()
	{
		using var host = new Host();
		host.Provider.Answer = [LinkWithATarget()];

		using DocumentLinkController controller = host.Create();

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
	public void ARequestThatFails_KeepsTheShownLinks_AndIsLogged()
	{
		using var host = new Host();
		host.Provider.Answer = [LinkWithATarget()];

		using DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		host.Provider.Failure = new InvalidOperationException("The server failed.");
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay);
		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1110));

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public void AThrowingShowHook_IsContainedAndLogged()
	{
		using var host = new Host();

		host.Provider.Answer = [LinkWithATarget()];
		host.ShowFailure = new InvalidOperationException("The editor failed.");

		using DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Logger.Entries.Any(entry => entry.EventId.Id == 1111));
	}

	[TestMethod]
	public async Task OpenAsync_HandsTheTargetOfALinkToTheHost()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		Assert.IsTrue(await controller.OpenAsync(LinkWithATarget(), TestContext.CancellationToken));
		Assert.AreSame(s_target, Assert.ContainsSingle(host.Opened));
	}

	[TestMethod]
	public async Task OpenAsync_ALinkWithoutATarget_IsResolvedFirstWhenTheProviderResolves()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		var unresolved = new DocumentLink(new TextRange(22, 8));
		host.Provider.ResolvedTarget = s_target;

		Assert.IsTrue(await controller.OpenAsync(unresolved, TestContext.CancellationToken));

		Assert.AreSame(unresolved, Assert.ContainsSingle(host.Provider.Resolved));
		Assert.AreSame(s_target, Assert.ContainsSingle(host.Opened));
	}

	[TestMethod]
	public async Task OpenAsync_ALinkTheProviderCannotResolve_OpensNothing()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		Assert.IsFalse(await controller.OpenAsync(new DocumentLink(new TextRange(22, 8)), TestContext.CancellationToken));
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task OpenAsync_WhenTheHostDeclines_ReportsFalse()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		host.OpenResult = false;

		Assert.IsFalse(await controller.OpenAsync(LinkWithATarget(), TestContext.CancellationToken));
		Assert.HasCount(1, host.Opened);
	}

	[TestMethod]
	public async Task OpenAsync_AfterTheDocumentWasReplaced_StillOpensTheTarget()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		controller.HandleDocumentReplaced();

		Assert.IsTrue(await controller.OpenAsync(LinkWithATarget(), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task OpenAsync_AfterDisposal_OpensNothing()
	{
		using var host = new Host();
		DocumentLinkController controller = host.Create();

		controller.Dispose();

		Assert.IsFalse(await controller.OpenAsync(LinkWithATarget(), TestContext.CancellationToken));
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task OpenAsync_AFaultOfTheHostOrTheProvider_ReachesTheCaller()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		host.OpenFailure = new InvalidOperationException("The host failed.");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => controller.OpenAsync(LinkWithATarget(), TestContext.CancellationToken));

		host.OpenFailure = null;
		host.Provider.ResolveFailure = new InvalidOperationException("The server failed.");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			controller.OpenAsync(new DocumentLink(new TextRange(22, 8)), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public void OpenAsync_CanceledByTheCallerWhileTheHostOpens_CancelsTheTask()
	{
		using var host = new Host { OpenGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
		using DocumentLinkController controller = host.Create();
		using var cancellation = new CancellationTokenSource();

		Task<bool> open = controller.OpenAsync(LinkWithATarget(), cancellation.Token);

		cancellation.Cancel();
		host.Dispatcher.PumpUntil(() => open.IsCompleted);

		Assert.IsTrue(open.IsCanceled);
		Assert.IsTrue(Assert.ContainsSingle(host.OpenTokens).IsCancellationRequested);
	}

	[TestMethod]
	public void OpenAsync_CanceledByTheCallerWhileTheLinkResolves_CancelsTheTask()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();
		using var cancellation = new CancellationTokenSource();

		host.Provider.ResolveGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Provider.ResolvedTarget = s_target;

		Task<bool> open = controller.OpenAsync(new DocumentLink(new TextRange(22, 8)), cancellation.Token);

		cancellation.Cancel();
		host.Dispatcher.PumpUntil(() => open.IsCompleted);

		Assert.IsTrue(open.IsCanceled);
		Assert.IsTrue(Assert.ContainsSingle(host.Provider.ResolveTokens).IsCancellationRequested);
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public void OpenAsync_CanceledBeforeTheCall_CancelsTheTaskAndResolvesAndOpensNothing()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		Task<bool> open = controller.OpenAsync(new DocumentLink(new TextRange(22, 8)), new CancellationToken(canceled: true));

		Assert.IsTrue(open.IsCanceled);
		Assert.IsEmpty(host.Provider.Resolved);
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public void OpenAsync_DisposedWhileTheHostOpens_CancelsTheHostTokenAndReportsFalse()
	{
		using var host = new Host { OpenGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
		DocumentLinkController controller = host.Create();
		using var cancellation = new CancellationTokenSource();

		Task<bool> open = controller.OpenAsync(LinkWithATarget(), cancellation.Token);

		controller.Dispose();
		host.Dispatcher.PumpUntil(() => open.IsCompleted);

		Assert.IsTrue(Assert.ContainsSingle(host.OpenTokens).IsCancellationRequested);
		Assert.IsTrue(open.IsCompletedSuccessfully);
		Assert.IsFalse(open.Result);
		Assert.IsFalse(cancellation.IsCancellationRequested);
	}

	[TestMethod]
	public void OpenAsync_DisposedWhileTheLinkResolves_CancelsTheResolveAndReportsFalse()
	{
		using var host = new Host();
		DocumentLinkController controller = host.Create();

		host.Provider.ResolveGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		host.Provider.ResolvedTarget = s_target;

		Task<bool> open = controller.OpenAsync(new DocumentLink(new TextRange(22, 8)), TestContext.CancellationToken);

		controller.Dispose();
		host.Dispatcher.PumpUntil(() => open.IsCompleted);

		Assert.IsTrue(Assert.ContainsSingle(host.Provider.ResolveTokens).IsCancellationRequested);
		Assert.IsTrue(open.IsCompletedSuccessfully);
		Assert.IsFalse(open.Result);
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task OpenAsync_RejectsANullLink()
	{
		using var host = new Host();
		using DocumentLinkController controller = host.Create();

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => controller.OpenAsync(null!, TestContext.CancellationToken));
	}

	[TestMethod]
	public void Dispose_CancelsTheRequestInFlight_DropsItsAnswer_AndDetachesOnce()
	{
		using var host = new Host();
		DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntilIdle();
		int shownCount = host.Shown.Count;

		PendingRequest request = host.StartHeldRequest(controller);

		// The edit arms the debounce timer, which disposal cancels.
		controller.HandleTextChanged();

		controller.Dispose();
		controller.Dispose();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.AreEqual(1, host.DetachCount);

		request.Complete([LinkWithATarget()]);
		controller.HandleTextChanged();
		host.Dispatcher.Advance(s_debounceDelay + s_debounceDelay);
		host.Settle();

		Assert.HasCount(shownCount, host.Shown);
		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public void HandleDocumentReplaced_RemovesTheLinks_CancelsTheRequestInFlight_AndAsksNothingMore()
	{
		using var host = new Host();
		host.Provider.Answer = [LinkWithATarget()];

		using DocumentLinkController controller = host.Create();

		host.Dispatcher.PumpUntil(() => host.Shown.Count == 1);

		PendingRequest request = host.StartHeldRequest(controller);

		// The edit arms the debounce timer, which the swap cancels, and a second call does nothing.
		controller.HandleTextChanged();

		controller.HandleDocumentReplaced();
		controller.HandleDocumentReplaced();

		Assert.IsTrue(request.Token.IsCancellationRequested);
		Assert.HasCount(2, host.Shown);
		Assert.IsEmpty(host.Shown[^1]);

		request.Complete([LinkWithATarget()]);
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

		var hooks = new DocumentLinkControllerHooks
		{
			GetText = static () => string.Empty,
			ShowLinks = static _ => { },
			TryOpenAsync = static (_, _) => Task.FromResult(true),
		};

		var provider = new ScriptedDocumentLinkProvider();

		Assert.ThrowsExactly<ArgumentException>(() => new DocumentLinkController(documentUri: TestDocumentUris.Of(" "), provider, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentLinkController(DocumentUri, provider: null!, hooks, dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentLinkController(DocumentUri, provider, hooks, dispatcher: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentLinkController(DocumentUri, provider, hooks: null!, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentLinkController(
				DocumentUri,
				provider,

				hooks: new DocumentLinkControllerHooks
				{
					GetText = null!,
					ShowLinks = hooks.ShowLinks,
					TryOpenAsync = hooks.TryOpenAsync,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentLinkController(
				DocumentUri,
				provider,

				hooks: new DocumentLinkControllerHooks
				{
					GetText = hooks.GetText,
					ShowLinks = null!,
					TryOpenAsync = hooks.TryOpenAsync,
				},

				dispatcher
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentLinkController(
				DocumentUri,
				provider,

				hooks: new DocumentLinkControllerHooks
				{
					GetText = hooks.GetText,
					ShowLinks = hooks.ShowLinks,
					TryOpenAsync = null!,
				},

				dispatcher
			)
		);

		Exception? offThreadFailure = null;

		var thread = new Thread(() =>
		{
			try
			{
				new DocumentLinkController(DocumentUri, provider, hooks, dispatcher).Dispose();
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
		Assert.AreEqual(TimeSpan.FromMilliseconds(500.0), DocumentLinkControllerOptions.Default.DebounceDelay);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			DocumentLinkControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.FromMilliseconds(-1.0),
			}
		);
	}

	public TestContext TestContext { get; set; } = null!;

	/// <summary>A request the provider received, which a test completes when the provider holds its answers.</summary>
	private sealed class PendingRequest(DocumentLinkRequest request, CancellationToken token)
	{
		private readonly TaskCompletionSource<IReadOnlyList<DocumentLink>?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal DocumentLinkRequest Request { get; } = request;

		internal CancellationToken Token { get; } = token;

		internal Task<IReadOnlyList<DocumentLink>?> Answer => _answer.Task;

		// The provider ignores the token on purpose, so the controller's own checks decide whether a late answer is shown.
		internal void Complete(IReadOnlyList<DocumentLink>? links) => _answer.TrySetResult(links);

		internal void Fail(Exception exception) => _answer.TrySetException(exception);
	}

	private sealed class ScriptedDocumentLinkProvider : IDocumentLinkProvider, IDocumentLinkResolver
	{
		internal List<PendingRequest> Requests { get; } = [];

		internal List<DocumentLink> Resolved { get; } = [];

		internal List<CancellationToken> ResolveTokens { get; } = [];

		internal TaskCompletionSource? ResolveGate { get; set; }

		internal IReadOnlyList<DocumentLink>? Answer { get; set; } = [];

		internal Exception? Failure { get; set; }

		internal Exception? ResolveFailure { get; set; }

		internal DocumentUri? ResolvedTarget { get; set; }

		internal bool Hold { get; set; }

		public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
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

		public async Task<DocumentLink> ResolveAsync(DocumentLink link, CancellationToken cancellationToken = default)
		{
			Resolved.Add(link);
			ResolveTokens.Add(cancellationToken);

			if (ResolveFailure is { } failure)
				throw failure;

			// A resolve call that waits for its gate stops when its token is canceled, as a server request does.
			if (ResolveGate is { } gate)
				await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(true);

			return ResolvedTarget is { } target ? new DocumentLink(link.Range, target) : link;
		}
	}

	/// <summary>Owns the dispatcher, the provider and the editor hooks one controller test drives.</summary>
	private sealed class Host : IDisposable
	{
		internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

		internal ScriptedDocumentLinkProvider Provider { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal string Text { get; set; } = Source;

		internal List<IReadOnlyList<DocumentLink>> Shown { get; } = [];

		internal List<DocumentUri> Opened { get; } = [];

		internal List<CancellationToken> OpenTokens { get; } = [];

		// A host opening that waits until the test completes it, and stops when its token is canceled.
		internal TaskCompletionSource? OpenGate { get; set; }

		internal Exception? ShowFailure { get; set; }

		internal Exception? OpenFailure { get; set; }

		internal bool OpenResult { get; set; } = true;

		internal int DetachCount { get; private set; }

		internal DocumentLinkController Create()
		{
			var hooks = new DocumentLinkControllerHooks
			{
				GetText = () => Text,

				ShowLinks = links =>
				{
					Shown.Add(links);

					if (ShowFailure is { } failure)
						throw failure;
				},

				TryOpenAsync = async (target, token) =>
				{
					Opened.Add(target);
					OpenTokens.Add(token);

					if (OpenFailure is { } failure)
						throw failure;

					if (OpenGate is { } gate)
						await gate.Task.WaitAsync(token).ConfigureAwait(true);

					return OpenResult;
				},

				Detach = () => DetachCount++,
			};

			return new DocumentLinkController(
				DocumentUri,
				Provider,
				hooks,
				Dispatcher,

				options: DocumentLinkControllerOptions.Default with
				{
					DebounceDelay = s_debounceDelay,
				},

				Logger
			);
		}

		// An edit starts the request once the text settles, and the provider holds its answer until the test completes it.
		internal PendingRequest StartHeldRequest(DocumentLinkController controller)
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
