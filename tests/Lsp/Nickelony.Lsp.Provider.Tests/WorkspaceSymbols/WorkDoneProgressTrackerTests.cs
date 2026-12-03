using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class WorkDoneProgressTrackerTests
{
	private static WorkDoneProgress Report(string token, WorkDoneProgressKind kind) => new(token, kind, Title: null, Message: null, Percentage: null);

	[TestMethod]
	public void ABegin_OpensTheToken_AndTheEndClosesIt()
	{
		var tracker = new WorkDoneProgressTracker();

		Assert.IsFalse(tracker.IsWorking);

		tracker.Observe(Report("load", WorkDoneProgressKind.Begin));
		tracker.Observe(Report("load", WorkDoneProgressKind.Report));

		Assert.IsTrue(tracker.IsWorking);

		tracker.Observe(Report("load", WorkDoneProgressKind.End));

		Assert.IsFalse(tracker.IsWorking);
	}

	[TestMethod]
	public void SeveralTokens_KeepTheTrackerWorkingUntilTheLastEnds()
	{
		var tracker = new WorkDoneProgressTracker();

		tracker.Observe(Report("a", WorkDoneProgressKind.Begin));
		tracker.Observe(Report("b", WorkDoneProgressKind.Begin));
		tracker.Observe(Report("a", WorkDoneProgressKind.End));

		Assert.IsTrue(tracker.IsWorking);

		tracker.Observe(Report("b", WorkDoneProgressKind.End));

		Assert.IsFalse(tracker.IsWorking);
	}

	[TestMethod]
	public async Task AnEndOfAnUnknownToken_AndAReportWithoutABegin_OpenNothing()
	{
		var tracker = new WorkDoneProgressTracker();

		tracker.Observe(Report("x", WorkDoneProgressKind.End));
		tracker.Observe(Report("y", WorkDoneProgressKind.Report));

		Assert.IsFalse(tracker.IsWorking);

		await tracker
			.WaitUntilIdleAsync(TestContext.CancellationToken)
			.WaitAsync(TimeSpan.FromSeconds(1), TestContext.CancellationToken)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task WaitUntilIdleAsync_CompletesWhenTheLastTokenCloses()
	{
		var tracker = new WorkDoneProgressTracker();

		tracker.Observe(Report("load", WorkDoneProgressKind.Begin));

		Task first = tracker.WaitUntilIdleAsync(TestContext.CancellationToken);
		Task second = tracker.WaitUntilIdleAsync(TestContext.CancellationToken);

		Assert.IsFalse(first.IsCompleted);

		tracker.Observe(Report("load", WorkDoneProgressKind.End));

		await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task Reset_ClosesEveryTokenAndCompletesTheWaiters()
	{
		var tracker = new WorkDoneProgressTracker();

		tracker.Observe(Report("load", WorkDoneProgressKind.Begin));

		Task wait = tracker.WaitUntilIdleAsync(TestContext.CancellationToken);

		tracker.Reset();

		await wait.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(tracker.IsWorking);
	}

	[TestMethod]
	public async Task WaitUntilIdleAsync_ObservesItsToken()
	{
		var tracker = new WorkDoneProgressTracker();
		using var cancellation = new CancellationTokenSource();

		tracker.Observe(Report("load", WorkDoneProgressKind.Begin));

		Task wait = tracker.WaitUntilIdleAsync(cancellation.Token);

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => wait).ConfigureAwait(false);
		Assert.IsTrue(tracker.IsWorking, "A canceled wait leaves the work open.");
	}

	[TestMethod]
	public void AnObserverOfTheHooks_SeesTheReportsOfTheClientAndOpensTheProgressHookWithoutAHostHook()
	{
		var tracker = new WorkDoneProgressTracker();
		var hostReports = new List<WorkDoneProgress>();

		LanguageServerClientHooks withoutHost = ClientHooksFactory.Create(
			hooks: new LanguageServerFeatureProviderHooks(),
			identityPolicy: TestPaths.IdentityPolicy,
			logger: Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
			observeProgress: tracker.Observe
		);

		LanguageServerClientHooks withHost = ClientHooksFactory.Create(
			hooks: new LanguageServerFeatureProviderHooks { Progress = hostReports.Add },
			identityPolicy: TestPaths.IdentityPolicy,
			logger: Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
			observeProgress: tracker.Observe
		);

		Assert.IsNotNull(withoutHost.Progress);

		withoutHost.Progress!(
			new ProgressParams("load", new WorkDoneProgressPayload(Kind: "begin", Title: "Loading", Message: null, Percentage: null))
		);

		Assert.IsTrue(tracker.IsWorking);

		withHost.Progress!(new ProgressParams("load", new WorkDoneProgressPayload(Kind: "end", Title: null, Message: null, Percentage: null)));

		Assert.IsFalse(tracker.IsWorking);
		Assert.AreEqual(WorkDoneProgressKind.End, Assert.ContainsSingle(hostReports).Kind, "The host hook still hears every report.");
	}

	[TestMethod]
	public async Task AProviderOverTheClientItCreated_IsLoadingWhileTheServerHasOpenWork()
	{
		using var provider = new LanguageServerFeatureProvider(
			TestProviders.Profile,
			[TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "missing-server.exe")
		);

		var readiness = (IWorkspaceSymbolReadiness)provider;

		Assert.IsFalse(readiness.IsLoading);
		Assert.IsNotNull(provider.ClientHooks?.Progress);

		provider.ClientHooks!.Progress!(
			new ProgressParams("load", new WorkDoneProgressPayload(Kind: "begin", Title: "Loading projects", Message: null, Percentage: null))
		);

		Assert.IsTrue(readiness.IsLoading);

		Task wait = readiness.WaitUntilLoadedAsync(TestContext.CancellationToken);

		Assert.IsFalse(wait.IsCompleted);

		provider.ClientHooks.Progress(
			new ProgressParams("load", new WorkDoneProgressPayload(Kind: "end", Title: null, Message: null, Percentage: null))
		);

		await wait.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(readiness.IsLoading);
	}

	[TestMethod]
	public async Task DisposingTheProvider_EndsTheWaitOfASearch()
	{
		var provider = new LanguageServerFeatureProvider(
			TestProviders.Profile,
			[TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "missing-server.exe")
		);

		provider.ClientHooks!.Progress!(
			new ProgressParams("load", new WorkDoneProgressPayload(Kind: "begin", Title: null, Message: null, Percentage: null))
		);

		Task wait = ((IWorkspaceSymbolReadiness)provider).WaitUntilLoadedAsync(TestContext.CancellationToken);

		provider.Dispose();

		await wait.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
	}

	public TestContext TestContext { get; set; } = null!;
}
