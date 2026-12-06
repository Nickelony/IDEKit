using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how the provider hands the trace level of the host to the server.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderTraceTests
{
	[TestMethod]
	[DataRow(ServerTraceMode.Off, TraceValue.Off)]
	[DataRow(ServerTraceMode.Messages, TraceValue.Messages)]
	[DataRow(ServerTraceMode.Verbose, TraceValue.Verbose)]
	public void Constructor_WithATraceOption_HandsTheLevelToTheClient(ServerTraceMode level, TraceValue expected)
	{
		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
			options: new LanguageServerFeatureProviderOptions { Trace = level }
		);

		Assert.AreEqual(expected, provider.ClientSpecification?.Options.Trace);
	}

	[TestMethod]
	public void Constructor_WithALogTraceHook_HandsTheTraceMessagesOfTheClientToTheHost()
	{
		var received = new List<ServerTraceMessage>();

		using var provider = new LanguageServerFeatureProvider(
			profile: TestProviders.Profile,
			workspaceRootFolderPaths: [TestPaths.Root],
			serverExecutablePath: Path.Combine(TestPaths.Root, "server.exe"),
			hooks: new LanguageServerFeatureProviderHooks { LogTrace = received.Add }
		);

		provider.ClientHooks!.LogTrace!(new LogTraceParams("Received request 'initialize'"));

		Assert.AreEqual(new ServerTraceMessage("Received request 'initialize'"), Assert.ContainsSingle(received));
	}

	[TestMethod]
	public async Task SetTraceAsync_ThroughTheLifecycleTarget_SendsTheLevelToTheServer()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		// A host that holds the provider as its interface tests for the target and reaches the same member.
		ILanguageServerFeatureProvider held = provider;
		ILanguageServerLifecycleTarget target = Assert.IsInstanceOfType<ILanguageServerLifecycleTarget>(held);

		await target.SetTraceAsync(ServerTraceMode.Messages, TestContext.CancellationToken);

		Assert.AreEqual("messages", client.GetLastNotificationParameters(LspMethodNames.SetTrace).GetProperty("value").GetString());
	}

	[TestMethod]
	public async Task SetTraceAsync_SendsTheLevelToTheServer()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await provider.SetTraceAsync(ServerTraceMode.Verbose, TestContext.CancellationToken);

		Assert.AreEqual("verbose", client.GetLastNotificationParameters(LspMethodNames.SetTrace).GetProperty("value").GetString());
	}

	[TestMethod]
	public async Task SetTraceAsync_WithoutAClient_CompletesWithoutSending()
	{
		using var provider = new LanguageServerFeatureProvider(TestProviders.Profile, [TestPaths.Root], serverExecutablePath: null);

		await provider.SetTraceAsync(ServerTraceMode.Messages, TestContext.CancellationToken);

		Assert.IsFalse(provider.IsAvailable);
	}

	[TestMethod]
	public async Task SetTraceAsync_WhenTheConnectionFailsUnderTheCall_CompletesBecauseTheClientKeepsTheLevel()
	{
		using var client = new FakeLanguageServerClient
		{
			SendNotificationHandler = static (_, _, _) => throw new LanguageServerConnectionUnavailableException(),
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await provider.SetTraceAsync(ServerTraceMode.Messages, TestContext.CancellationToken);
	}

	[TestMethod]
	public async Task SetTraceAsync_WhenTheClientWasDisposedBeforeTheProvider_Completes()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		client.Dispose();

		await provider.SetTraceAsync(ServerTraceMode.Messages, TestContext.CancellationToken);
	}

	[TestMethod]
	public async Task SetTraceAsync_WithACanceledToken_ThrowsOperationCanceledException()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => provider.SetTraceAsync(ServerTraceMode.Messages, canceled.Token));
	}

	[TestMethod]
	public async Task SetTraceAsync_AfterDisposal_SendsNothing()
	{
		using var client = new FakeLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		provider.Dispose();
		await provider.SetTraceAsync(ServerTraceMode.Messages, TestContext.CancellationToken);

		Assert.AreEqual(0, client.GetSentMethodCount(LspMethodNames.SetTrace));
	}

	[TestMethod]
	public void SetTraceAsync_UndefinedLevel_ThrowsArgumentOutOfRangeException()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = provider.SetTraceAsync((ServerTraceMode)99, TestContext.CancellationToken));
	}

	public required TestContext TestContext { get; set; }
}
