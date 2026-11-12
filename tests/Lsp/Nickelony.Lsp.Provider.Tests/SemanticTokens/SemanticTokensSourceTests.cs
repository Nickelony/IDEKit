using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the semantic-tokens source's refresh, read and announce paths directly, without a provider.</summary>
[TestClass]
public sealed class SemanticTokensSourceTests
{
	private const string Content = "local a = 1";

	private static readonly TimeSpan s_waitTimeout = TimeSpan.FromSeconds(5);

	private static SemanticTokensSource CreateSource(SynchronizerTestHost fixture) =>
		new(context: fixture.Context, requestRunner: fixture.Runner, scheduler: fixture.Scheduler, events: fixture.Events);

	private static async Task<MirroredDocumentSnapshot> OpenAsync(SynchronizerTestHost fixture, string filePath, long? hostVersion = null)
	{
		fixture.Synchronizer.Open(filePath, Content, hostVersion);

		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync("textDocument/didOpen", 1, s_waitTimeout));

		return fixture.Documents.GetDocumentSnapshot(filePath) ?? throw new InvalidOperationException("The opened document should be tracked.");
	}

	private static async Task<MirroredDocumentSnapshot> UpdateAsync(SynchronizerTestHost fixture, string filePath, string content, long? hostVersion, int sentChanges)
	{
		fixture.Synchronizer.Update(filePath, content, hostVersion);

		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync("textDocument/didChange", sentChanges, s_waitTimeout));

		return fixture.Documents.GetDocumentSnapshot(filePath) ?? throw new InvalidOperationException("The updated document should be tracked.");
	}

	// A server whose answer to the full request waits for the test, which moves the document on meanwhile.
	private static FakeLanguageServerClient CreateHeldClient(TaskCompletionSource<object?> answer)
	{
		return new()
		{
			IsReady = false,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["keyword"],

			SendRequestHandler = (method, _, _) =>
				string.Equals(method, LspMethodNames.SemanticTokensFull, StringComparison.Ordinal) ? answer.Task : Task.FromResult<object?>(null),
		};
	}

	[TestMethod]
	public async Task Trigger_DecodesTheTokensStoresThemAndRaisesTheEvent()
	{
		using var client = new FakeLanguageServerClient
		{
			IsReady = false,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["keyword"],

			SendRequestHandler = (method, _, _) =>
				Task.FromResult<object?>(
					string.Equals(method, LspMethodNames.SemanticTokensFull, StringComparison.Ordinal)
						? new SemanticTokensResponse([0, 0, 5, 0, 0])
						: null
				),
		};

		using var fixture = new SynchronizerTestHost(client);
		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (raised)
				raised.Add(eventArgs);
		};

		string filePath = TestPaths.Script("a.lua");
		MirroredDocumentSnapshot document = await OpenAsync(fixture, filePath, hostVersion: 7);

		source.Trigger(document);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => raised.Count == 1, s_waitTimeout));

		SemanticToken token = Assert.ContainsSingle(raised[0].SemanticTokens);

		Assert.AreEqual(TestDocumentUris.Of(filePath).ToString(), raised[0].DocumentUri.ToString());
		Assert.AreEqual(new TextRange(0, 5), token.Range);
		Assert.AreEqual("keyword", token.Type);
		Assert.AreEqual(token, Assert.ContainsSingle(fixture.Documents.GetSemanticTokens(filePath)));

		// The version is the host's version of the text plus one, because 0 stands for a text without a number.
		Assert.AreEqual(8L, raised[0].Version);
		Assert.AreEqual(8L, source.GetSemanticTokensVersion(TestDocumentUris.Of(filePath)));
	}

	[TestMethod]
	public async Task Trigger_ForATextTheHostStatedNoVersionFor_StatesZero()
	{
		using var client = new FakeLanguageServerClient
		{
			IsReady = false,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["keyword"],
			SendRequestHandler = (_, _, _) => Task.FromResult<object?>(new SemanticTokensResponse([0, 0, 5, 0, 0])),
		};

		using var fixture = new SynchronizerTestHost(client);
		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (raised)
				raised.Add(eventArgs);
		};

		string filePath = TestPaths.Script("a.lua");
		MirroredDocumentSnapshot document = await OpenAsync(fixture, filePath);

		source.Trigger(document);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => raised.Count == 1, s_waitTimeout));

		Assert.AreEqual(0L, raised[0].Version);
		Assert.AreEqual(0L, source.GetSemanticTokensVersion(TestDocumentUris.Of(filePath)));
	}

	[TestMethod]
	public async Task Trigger_ForAHostVersionBelowZero_StatesZero()
	{
		using var client = new FakeLanguageServerClient
		{
			IsReady = false,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["keyword"],
			SendRequestHandler = (_, _, _) => Task.FromResult<object?>(new SemanticTokensResponse([0, 0, 5, 0, 0])),
		};

		using var fixture = new SynchronizerTestHost(client);
		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (raised)
				raised.Add(eventArgs);
		};

		string filePath = TestPaths.Script("a.lua");
		MirroredDocumentSnapshot document = await OpenAsync(fixture, filePath, hostVersion: -3);

		source.Trigger(document);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => raised.Count == 1, s_waitTimeout));

		// A stamp names the text with a number of zero or more, so a negative host version names none.
		Assert.AreEqual(0L, raised[0].Version);
	}

	[TestMethod]
	public async Task Trigger_WhenTheDocumentMovedOnBeforeTheAnswer_StoresTheSetAndStatesTheVersionOfTheTextItDescribes()
	{
		var answer = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		using FakeLanguageServerClient client = CreateHeldClient(answer);
		using var fixture = new SynchronizerTestHost(client);

		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (raised)
				raised.Add(eventArgs);
		};

		string filePath = TestPaths.Script("a.lua");
		MirroredDocumentSnapshot document = await OpenAsync(fixture, filePath, hostVersion: 10);

		source.Trigger(document);
		Assert.IsTrue(await client.WaitForMethodCountAsync(LspMethodNames.SemanticTokensFull, 1, s_waitTimeout));

		// The person typed, and the host published the new text before the server answered for the old one.
		MirroredDocumentSnapshot moved = await UpdateAsync(fixture, filePath, content: "local a = 12", hostVersion: 11, sentChanges: 1);

		Assert.IsGreaterThan(document.Version, moved.Version);

		answer.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0]));

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => raised.Count == 1, s_waitTimeout));

		// The set describes the text numbered 10, so the editor can carry it through the change that is numbered 11.
		Assert.AreEqual(11L, raised[0].Version);
		Assert.AreEqual(11L, source.GetSemanticTokensVersion(TestDocumentUris.Of(filePath)));
		Assert.AreEqual(new TextRange(0, 5), Assert.ContainsSingle(fixture.Documents.GetSemanticTokens(filePath)).Range);
	}

	[TestMethod]
	public async Task Trigger_WhenTheDocumentMovedOnAndTheHostNumberedNoText_RefusesTheLateSet()
	{
		var answer = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		using FakeLanguageServerClient client = CreateHeldClient(answer);
		using var fixture = new SynchronizerTestHost(client);

		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (raised)
				raised.Add(eventArgs);
		};

		string filePath = TestPaths.Script("a.lua");
		MirroredDocumentSnapshot document = await OpenAsync(fixture, filePath);

		source.Trigger(document);
		Assert.IsTrue(await client.WaitForMethodCountAsync(LspMethodNames.SemanticTokensFull, 1, s_waitTimeout));

		await UpdateAsync(fixture, filePath, content: "local a = 12", hostVersion: null, sentChanges: 1);

		answer.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0]));

		// Without a number the set would color the text now as the text before, so it waits for the refresh of the new text.
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.IsEmpty(raised);
		Assert.IsEmpty(fixture.Documents.GetSemanticTokens(filePath));
	}

	[TestMethod]
	public async Task Trigger_WhenTheDocumentWasClosedBeforeTheAnswer_RefusesTheSet()
	{
		var answer = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		using FakeLanguageServerClient client = CreateHeldClient(answer);
		using var fixture = new SynchronizerTestHost(client);

		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (raised)
				raised.Add(eventArgs);
		};

		string filePath = TestPaths.Script("a.lua");
		MirroredDocumentSnapshot document = await OpenAsync(fixture, filePath, hostVersion: 10);

		source.Trigger(document);
		Assert.IsTrue(await client.WaitForMethodCountAsync(LspMethodNames.SemanticTokensFull, 1, s_waitTimeout));

		fixture.Synchronizer.Close(filePath);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, s_waitTimeout));

		answer.SetResult(new SemanticTokensResponse([0, 0, 5, 0, 0]));
		await fixture.Context.WaitForBackgroundTasksAsync();

		Assert.IsEmpty(raised);
		Assert.IsEmpty(fixture.Documents.GetSemanticTokens(filePath));
	}

	[TestMethod]
	public async Task Trigger_OnAServerWithoutSemanticTokenSupport_SendsNoRequest()
	{
		using var fixture = new SynchronizerTestHost();

		SemanticTokensSource source = CreateSource(fixture);
		MirroredDocumentSnapshot document = await OpenAsync(fixture, TestPaths.Script("a.lua"));

		// The refresh decides on the negotiated capability before its first await.
		source.Trigger(document);

		Assert.DoesNotContain(LspMethodNames.SemanticTokensFull, fixture.Client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task Trigger_OnAServerWhoseLegendIsEmpty_SendsNoRequest()
	{
		using var client = new FakeLanguageServerClient { IsReady = false, SupportsSemanticTokensFull = true };
		using var fixture = new SynchronizerTestHost(client);

		SemanticTokensSource source = CreateSource(fixture);
		MirroredDocumentSnapshot document = await OpenAsync(fixture, TestPaths.Script("a.lua"));

		// The refresh decides on the negotiated legend before its first await.
		source.Trigger(document);

		Assert.DoesNotContain(LspMethodNames.SemanticTokensFull, client.GetSentMethodNames());
	}

	[TestMethod]
	public void GetSemanticTokens_ForADocumentThatIsNoFileOrAClosedProvider_ReturnsAnEmptyList()
	{
		using var fixture = new SynchronizerTestHost();
		SemanticTokensSource source = CreateSource(fixture);

		Assert.IsEmpty(source.GetSemanticTokens(TestDocumentUris.NonFile));
		Assert.AreEqual(0, source.GetSemanticTokensVersion(TestDocumentUris.NonFile));

		fixture.Disposal.Signal();

		Assert.IsEmpty(source.GetSemanticTokens(TestDocumentUris.Of(TestPaths.Script("a.lua"))));
		Assert.AreEqual(0, source.GetSemanticTokensVersion(TestDocumentUris.Of(TestPaths.Script("a.lua"))));
	}

	[TestMethod]
	public void RaiseUpdatedForRename_RaisesTheTokensCachedForTheNewPath()
	{
		using var fixture = new SynchronizerTestHost();
		SemanticTokensSource source = CreateSource(fixture);
		var raised = new List<SemanticTokensUpdatedEventArgs>();

		source.SemanticTokensUpdated += (_, eventArgs) => raised.Add(eventArgs);

		string newPath = TestPaths.Script("new.lua");

		source.RaiseUpdatedForRename(newPath);

		SemanticTokensUpdatedEventArgs eventArguments = Assert.ContainsSingle(raised);

		Assert.AreEqual(TestDocumentUris.Of(newPath).ToString(), eventArguments.DocumentUri.ToString());
		Assert.IsEmpty(eventArguments.SemanticTokens);
		Assert.AreEqual(0, eventArguments.Version);
	}
}
