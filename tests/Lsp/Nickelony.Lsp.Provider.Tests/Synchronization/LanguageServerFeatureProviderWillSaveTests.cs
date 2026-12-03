using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how a host that is about to write a document tells the server and applies the edits the server asks for.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderWillSaveTests
{
	private const string WillSave = "textDocument/willSave";
	private const string WillSaveWaitUntil = "textDocument/willSaveWaitUntil";

	private static readonly DocumentUri s_document = TestDocumentUris.Of(TestPaths.Script("save.lua"));

	private static FakeLanguageServerClient CreateClient(bool willSave, bool willSaveWaitUntil)
	{
		var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			TextDocumentSyncKind = TextDocumentSyncKind.Incremental,
			SupportsWillSave = willSave,
			SupportsWillSaveWaitUntil = willSaveWaitUntil,
		};

		client.SendRequestHandler = static (method, _, _) =>
			Task.FromResult<object?>(
				method == WillSaveWaitUntil
					? new[] { new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 5)), "local") }
					: null
			);

		return client;
	}

	private static LanguageServerFeatureProvider CreateProvider(
		FakeLanguageServerClient client,
		TimeProvider? timeProvider = null,
		TimeSpan? timeout = null
	)
	{
		LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default;

		if (timeout is { } bound)
			options = options with { WillSaveWaitUntilTimeout = bound };

		return TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client, options, timeProvider: timeProvider);
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheServerWantsBoth_SendsTheNotificationThenTheRequestAndReturnsTheEdits()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: true, willSaveWaitUntil: true);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		WorkspaceEdit? edit = await provider.WillSaveDocumentAsync(s_document, "  local a = 1", DocumentSaveReason.FocusOut);

		Assert.IsNotNull(edit);
		Assert.HasCount(1, edit.DocumentEdits);
		Assert.AreEqual(s_document, edit.DocumentEdits[0].DocumentUri);
		Assert.AreEqual("local", edit.DocumentEdits[0].TextEdits[0].NewText);

		string[] sent = client.GetSentMethodNames();
		Assert.IsLessThan(Array.IndexOf(sent, WillSaveWaitUntil), Array.IndexOf(sent, WillSave), string.Join(", ", sent));

		JsonElement notification = client.GetLastNotificationParameters(WillSave);

		Assert.AreEqual(
			FileUriConversion.FromPath(TestPaths.Script("save.lua")),
			notification.GetProperty("textDocument").GetProperty("uri").GetString()
		);

		Assert.AreEqual((int)TextDocumentSaveReason.FocusOut, notification.GetProperty("reason").GetInt32());

		JsonElement request = client.GetLastRequestParameters(WillSaveWaitUntil);
		Assert.AreEqual((int)TextDocumentSaveReason.FocusOut, request.GetProperty("reason").GetInt32());
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_SynchronizesTheTextBeforeTheServerAnswers()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: true, willSaveWaitUntil: true);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		await provider.WillSaveDocumentAsync(s_document, "  local a = 1", DocumentSaveReason.Manual);

		string[] sent = client.GetSentMethodNames();

		Assert.IsLessThan(Array.IndexOf(sent, WillSave), Array.IndexOf(sent, "textDocument/didOpen"), string.Join(", ", sent));
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheServerWantsOnlyTheNotification_SendsItAndReturnsNull()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: true, willSaveWaitUntil: false);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		WorkspaceEdit? edit = await provider.WillSaveDocumentAsync(s_document, "local a = 1", DocumentSaveReason.AfterDelay);

		Assert.IsNull(edit);
		Assert.AreEqual(1, client.GetSentMethodCount(WillSave));
		Assert.AreEqual(0, client.GetSentMethodCount(WillSaveWaitUntil));
		Assert.AreEqual((int)TextDocumentSaveReason.AfterDelay, client.GetLastNotificationParameters(WillSave).GetProperty("reason").GetInt32());
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheServerWantsOnlyTheRequest_SendsNoNotification()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: false, willSaveWaitUntil: true);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		WorkspaceEdit? edit = await provider.WillSaveDocumentAsync(s_document, "local a = 1", DocumentSaveReason.Manual);

		Assert.IsNotNull(edit);
		Assert.AreEqual(0, client.GetSentMethodCount(WillSave));
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheServerWantsNeither_SendsNothingAndReturnsNull()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: false, willSaveWaitUntil: false);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		WorkspaceEdit? edit = await provider.WillSaveDocumentAsync(s_document, "local a = 1", DocumentSaveReason.Manual);

		Assert.IsNull(edit);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheServerAnswersNothing_ReturnsNull()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: false, willSaveWaitUntil: true);
		client.SendRequestHandler = static (_, _, _) => Task.FromResult<object?>(null);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		Assert.IsNull(await provider.WillSaveDocumentAsync(s_document, "local a = 1", DocumentSaveReason.Manual));
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheServerIsSlowerThanTheTimeout_ReturnsNullWithoutTheLateEdits()
	{
		var time = new FakeTimeProvider();
		var answer = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

		using FakeLanguageServerClient client = CreateClient(willSave: false, willSaveWaitUntil: true);
		client.SendRequestHandler = (_, _, token) => answer.Task.WaitAsync(token);
		using LanguageServerFeatureProvider provider = CreateProvider(client, time, timeout: TimeSpan.FromMilliseconds(500));

		Task<WorkspaceEdit?> save = provider.WillSaveDocumentAsync(s_document, "local a = 1", DocumentSaveReason.Manual);

		Assert.IsTrue(await client.WaitForMethodCountAsync(WillSaveWaitUntil, 1, TimeSpan.FromSeconds(5)));
		Assert.IsFalse(save.IsCompleted);

		time.Advance(TimeSpan.FromMilliseconds(500));

		Assert.IsNull(await save.WaitAsync(TimeSpan.FromSeconds(5)));

		answer.TrySetResult(new[] { new TextEditPayload(null, "late") });
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_WhenTheCallerCancels_ThrowsOperationCanceledException()
	{
		var answer = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var cancellation = new CancellationTokenSource();

		using FakeLanguageServerClient client = CreateClient(willSave: false, willSaveWaitUntil: true);
		client.SendRequestHandler = (_, _, token) => answer.Task.WaitAsync(token);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		Task<WorkspaceEdit?> save = provider.WillSaveDocumentAsync(
			documentUri: s_document,
			documentText: "local a = 1",
			reason: DocumentSaveReason.Manual,
			cancellationToken: cancellation.Token
		);

		Assert.IsTrue(await client.WaitForMethodCountAsync(WillSaveWaitUntil, 1, TimeSpan.FromSeconds(5)));
		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() => save);
	}

	[TestMethod]
	public async Task WillSaveDocumentAsync_ForANullArgument_Throws()
	{
		using FakeLanguageServerClient client = CreateClient(willSave: true, willSaveWaitUntil: true);
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.WillSaveDocumentAsync(null!, "text", DocumentSaveReason.Manual));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.WillSaveDocumentAsync(s_document, null!, DocumentSaveReason.Manual));
	}

	[TestMethod]
	public void WillSaveWaitUntilTimeout_MustBePositive()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			LanguageServerFeatureProviderOptions.Default with
			{
				WillSaveWaitUntilTimeout = TimeSpan.Zero,
			}
		);

		Assert.AreEqual(TimeSpan.FromMilliseconds(1500), LanguageServerFeatureProviderOptions.Default.WillSaveWaitUntilTimeout);
	}
}
