namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the provider passes a change of the workspace folders on to its client and follows
/// it with the file watching.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderWorkspaceFolderTests
{
	[TestMethod]
	public async Task AddWorkspaceFolderAsync_PassesTheFolderToTheClient()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Applied, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot));
		Assert.AreSequenceEqual([TestPaths.SecondaryRoot], [.. client.WorkspaceFolders.RootFolderPaths]);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unchanged, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot));
	}

	[TestMethod]
	public async Task RemoveWorkspaceFolderAsync_PassesTheFolderToTheClient()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Applied, await provider.RemoveWorkspaceFolderAsync(TestPaths.SecondaryRoot));
		Assert.IsEmpty(client.WorkspaceFolders.RootFolderPaths);
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unchanged, await provider.RemoveWorkspaceFolderAsync(TestPaths.SecondaryRoot));
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_AfterDisposal_ChangeNothingAndReportUnavailable()
	{
		using var client = new FakeLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		provider.Dispose();

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await provider.RemoveWorkspaceFolderAsync(TestPaths.Root));
		Assert.IsEmpty(client.WorkspaceFolders.RootFolderPaths);
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_WithoutAClient_ReportUnavailable()
	{
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client: null);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Unavailable, await provider.RemoveWorkspaceFolderAsync(TestPaths.Root));
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_WithATokenCanceledBeforeTheCall_ReportCanceledAndChangeNothing()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Canceled, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellation.Token));
		Assert.AreEqual(WorkspaceFolderChangeOutcome.Canceled, await provider.RemoveWorkspaceFolderAsync(TestPaths.Root, cancellation.Token));
		Assert.IsEmpty(client.WorkspaceFolders.RootFolderPaths);
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_WhenTheClientEndsTheWaitForTheToken_ReportCanceled()
	{
		using var client = new FakeLanguageServerClient();
		using var cancellation = new CancellationTokenSource();

		client.AddWorkspaceFolderHandler = async (_, token) =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();

			return true;
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Canceled, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellation.Token));
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_ForAChangeThatAppliedBeforeTheTokenWasCanceled_ReportApplied()
	{
		using var client = new FakeLanguageServerClient();
		using var cancellation = new CancellationTokenSource();

		// The client applied the change and told the server, then the token was canceled: the change is done, so the outcome says so.
		client.AddWorkspaceFolderHandler = async (_, _) =>
		{
			await cancellation.CancelAsync();
			return true;
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		Assert.AreEqual(WorkspaceFolderChangeOutcome.Applied, await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, cancellation.Token));
	}

	[TestMethod]
	public async Task WorkspaceFolderMembers_ForAnEmptyPath_Throw()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => provider.AddWorkspaceFolderAsync(" "));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.RemoveWorkspaceFolderAsync(null!));
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_AfterTheProviderStarted_StartsTheWatcherOfTheNewFolder()
	{
		using var client = new FakeLanguageServerClient();
		var watchers = new RecordingFileWatcherFactory();

		watchers.UsePassiveWatcher(TestPaths.SecondaryRoot);

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			workspaceFileWatcherFactory: watchers.Factory
		);

		await provider.Composition.WorkspaceChanges.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None);
		await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot);

		await TestPolling.UntilAsync(
			() => watchers.CreationsFor(TestPaths.SecondaryRoot).Count == 1,
			TestPolling.DefaultTimeout,
			"The new folder should get a watcher."
		);

		Assert.IsNotNull(watchers.GetActiveWatcher(TestPaths.SecondaryRoot));

		await provider.RemoveWorkspaceFolderAsync(TestPaths.SecondaryRoot);

		Assert.IsNull(watchers.GetActiveWatcher(TestPaths.SecondaryRoot));
	}
}
