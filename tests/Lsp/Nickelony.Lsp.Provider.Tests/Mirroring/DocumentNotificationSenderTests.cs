using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the notification that each synchronization directive stands for, and the change a session
/// without a mode skips.
/// </summary>
[TestClass]
public sealed class DocumentNotificationSenderTests
{
	private static DocumentNotificationSender CreateSender(
		FakeLanguageServerClient? client,
		RecordingLogger? logger = null,
		Func<DocumentUri, string>? getLanguageId = null
	)
	{
		return new(TestProviderContext.Create(client, logger), getLanguageId ?? (static _ => "test"));
	}

	private static MirroredDocumentSnapshot CreateDocument(string content = "local a = 1", int version = 1)
	{
		string filePath = TestPaths.Script("a.lua");
		return new MirroredDocumentSnapshot(DocumentUri.FromLocalPath(filePath), content, version);
	}

	private static Task<bool> SendChangeAsync(
		DocumentNotificationSender sender,
		MirroredDocumentSnapshot document,
		DocumentChangeEdit? changeEdit = null
	)
	{
		return sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Change, document, changeEdit),
			CancellationToken.None
		);
	}

	private static int CountEntries(RecordingLogger logger, LogLevel level) => logger.Entries.Count(entry => entry.Level == level);

	[TestMethod]
	public async Task SendAsync_ForAClose_SendsDidCloseForTheDocumentUri()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1 };

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument();

		bool delivered = await sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, document),
			CancellationToken.None
		);

		Assert.IsTrue(delivered);
		Assert.AreSequenceEqual(["textDocument/didClose"], client.GetSentMethodNames());

		JsonElement textDocument = client.GetLastNotificationParameters("textDocument/didClose").GetProperty("textDocument");

		Assert.AreEqual(document.DocumentUri.ToString(), textDocument.GetProperty("uri").GetString());
	}

	[TestMethod]
	public async Task SendAsync_ForASaveTheServerAskedFor_SendsDidSaveForTheDocumentUri()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, SupportsDidSave = true };

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument();

		bool delivered = await sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Save, document),
			CancellationToken.None
		);

		Assert.IsTrue(delivered);
		Assert.AreSequenceEqual(["textDocument/didSave"], client.GetSentMethodNames());

		JsonElement parameters = client.GetLastNotificationParameters("textDocument/didSave");

		Assert.AreEqual(document.DocumentUri.ToString(), parameters.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.IsFalse(parameters.TryGetProperty("text", out _));
	}

	[TestMethod]
	public async Task SendAsync_ForASaveTheServerAskedToCarryTheText_SendsTheContent()
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			SupportsDidSave = true,
			DidSaveIncludesText = true,
		};

		DocumentNotificationSender sender = CreateSender(client);

		bool delivered = await sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Save, CreateDocument("local a = 3")),
			CancellationToken.None
		);

		Assert.IsTrue(delivered);
		Assert.AreEqual("local a = 3", client.GetLastNotificationParameters("textDocument/didSave").GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task SendAsync_ForASaveTheServerDidNotAskFor_SendsNothing()
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			SupportsDidSave = false,
			DidSaveIncludesText = true,
		};

		DocumentNotificationSender sender = CreateSender(client);

		bool delivered = await sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Save, CreateDocument()),
			CancellationToken.None
		);

		Assert.IsFalse(delivered);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendAsync_ForASaveWithoutASynchronizationMode_StillSendsItWhenTheServerAskedFor()
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			TextDocumentSyncKind = TextDocumentSyncKind.None,
			SupportsDidSave = true,
		};

		DocumentNotificationSender sender = CreateSender(client);

		Assert.IsTrue(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Save, CreateDocument()), CancellationToken.None)
		);
	}

	[TestMethod]
	public async Task SendAsync_ForAnOpen_SendsTheCurrentLanguageIdVersionAndContent()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1 };

		string languageId = "before";
		DocumentNotificationSender sender = CreateSender(client, getLanguageId: _ => languageId);
		MirroredDocumentSnapshot document = CreateDocument("local a = 1", version: 4);

		// The language identifier is read when the notification is sent, not when the sender is built.
		languageId = "after";

		bool delivered = await sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, document),
			CancellationToken.None
		);

		Assert.IsTrue(delivered);

		JsonElement textDocument = client.GetLastNotificationParameters("textDocument/didOpen").GetProperty("textDocument");

		Assert.AreEqual(document.DocumentUri.ToString(), textDocument.GetProperty("uri").GetString());
		Assert.AreEqual("after", textDocument.GetProperty("languageId").GetString());
		Assert.AreEqual(4, textDocument.GetProperty("version").GetInt32());
		Assert.AreEqual("local a = 1", textDocument.GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task SendAsync_ForAnOpenWithACanceledToken_StillSendsDidOpenWithoutTheToken()
	{
		bool tokenCouldBeCanceled = true;

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,

			SendNotificationHandler = (_, _, cancellationToken) =>
			{
				tokenCouldBeCanceled = cancellationToken.CanBeCanceled;
				return Task.CompletedTask;
			},
		};

		DocumentNotificationSender sender = CreateSender(client);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		bool delivered = await sender.SendAsync(
			new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, CreateDocument()),
			cancellation.Token
		);

		Assert.IsTrue(delivered);
		Assert.AreSequenceEqual(["textDocument/didOpen"], client.GetSentMethodNames());
		Assert.IsFalse(tokenCouldBeCanceled, "A committed open reaches the connection whatever the caller does.");
	}

	[TestMethod]
	public async Task SendAsync_ForAChangeWithACanceledToken_ThrowsAndSendsNothing()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1 };

		DocumentNotificationSender sender = CreateSender(client);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Change, CreateDocument()), cancellation.Token)
		);

		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendAsync_ForAChangeUnderIncrementalSynchronization_SendsTheChangedRange()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, TextDocumentSyncKind = TextDocumentSyncKind.Incremental };

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument("local a = 2", version: 2);

		var changeEdit = new DocumentChangeEdit(new TextPositionRange(new TextPosition(0, 10), new TextPosition(0, 11)), "2");

		Assert.IsTrue(await SendChangeAsync(sender, document, changeEdit));

		JsonElement parameters = client.GetLastNotificationParameters("textDocument/didChange");
		JsonElement change = parameters.GetProperty("contentChanges")[0];

		Assert.AreEqual(2, parameters.GetProperty("textDocument").GetProperty("version").GetInt32());
		Assert.AreEqual("2", change.GetProperty("text").GetString());
		Assert.AreEqual(10, change.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
		Assert.AreEqual(11, change.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task SendAsync_ForAChangeUnderIncrementalSynchronizationWithoutARange_SendsTheWholeContent()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, TextDocumentSyncKind = TextDocumentSyncKind.Incremental };

		DocumentNotificationSender sender = CreateSender(client);

		Assert.IsTrue(await SendChangeAsync(sender, CreateDocument("local a = 2", version: 2)));

		JsonElement change = client.GetLastNotificationParameters("textDocument/didChange").GetProperty("contentChanges")[0];

		Assert.AreEqual("local a = 2", change.GetProperty("text").GetString());
		Assert.IsFalse(change.TryGetProperty("range", out _));
	}

	[TestMethod]
	public async Task SendAsync_ForAChangeUnderFullSynchronization_SendsTheWholeContentEvenWithARange()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, TextDocumentSyncKind = TextDocumentSyncKind.Full };

		DocumentNotificationSender sender = CreateSender(client);

		var changeEdit = new DocumentChangeEdit(new TextPositionRange(new TextPosition(0, 10), new TextPosition(0, 11)), "2");

		Assert.IsTrue(await SendChangeAsync(sender, CreateDocument("local a = 2", version: 2), changeEdit));

		JsonElement change = client.GetLastNotificationParameters("textDocument/didChange").GetProperty("contentChanges")[0];

		Assert.AreEqual("local a = 2", change.GetProperty("text").GetString());
		Assert.IsFalse(change.TryGetProperty("range", out _));
	}

	[TestMethod]
	public async Task SendAsync_ForAChangeWithoutASynchronizationMode_SkipsItAndStillSendsTheOpenAndTheClose()
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, TextDocumentSyncKind = TextDocumentSyncKind.None };

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument();

		Assert.IsFalse(await SendChangeAsync(sender, document));
		Assert.IsEmpty(client.GetSentMethodNames());

		Assert.IsTrue(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, document), CancellationToken.None)
		);

		Assert.IsTrue(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, document), CancellationToken.None)
		);

		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/didClose"], client.GetSentMethodNames());
	}

	[TestMethod]
	[DataRow(null, true, DisplayName = "A server whose capabilities do not say")]
	[DataRow(true, true, DisplayName = "A server that asked for the open and close")]
	[DataRow(false, false, DisplayName = "A server that declined the open and close")]
	public void SendsOpenAndClose_FollowsTheOpenCloseOption(bool? openClose, bool expected)
	{
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, SupportsDidOpenClose = openClose };
		Assert.AreEqual(expected, CreateSender(client).SendsOpenAndClose);
	}

	[TestMethod]
	public void SendsOpenAndClose_WithoutAClient_IsTrue() => Assert.IsTrue(CreateSender(client: null).SendsOpenAndClose);

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Incremental)]
	[DataRow(TextDocumentSyncKind.Full)]
	[DataRow(TextDocumentSyncKind.None)]
	public async Task SendAsync_ForAnOpenAndACloseTheServerDeclined_SendsNothing(TextDocumentSyncKind kind)
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			TextDocumentSyncKind = kind,
			SupportsDidOpenClose = false,
		};

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument();

		Assert.IsFalse(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, document), CancellationToken.None)
		);

		Assert.IsFalse(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, document), CancellationToken.None)
		);

		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Incremental)]
	[DataRow(TextDocumentSyncKind.None)]
	public async Task SendAsync_ForAnOpenAndACloseTheServerAskedFor_SendsThemWhateverTheSynchronizationMode(TextDocumentSyncKind kind)
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			TextDocumentSyncKind = kind,
			SupportsDidOpenClose = true,
		};

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument();

		Assert.IsTrue(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, document), CancellationToken.None)
		);

		Assert.IsTrue(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, document), CancellationToken.None)
		);

		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/didClose"], client.GetSentMethodNames());
	}

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Incremental)]
	[DataRow(TextDocumentSyncKind.Full)]
	public async Task SendAsync_ForAChangeAndASaveToAServerThatDeclinedTheOpenAndClose_SendsThemAnyway(TextDocumentSyncKind kind)
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			TextDocumentSyncKind = kind,
			SupportsDidOpenClose = false,
			SupportsDidSave = true,
		};

		DocumentNotificationSender sender = CreateSender(client);
		MirroredDocumentSnapshot document = CreateDocument("local a = 2", version: 2);

		Assert.IsTrue(await SendChangeAsync(sender, document));

		Assert.IsTrue(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Save, document), CancellationToken.None)
		);

		Assert.AreSequenceEqual(["textDocument/didChange", "textDocument/didSave"], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendAsync_ForAChangeToAServerWithoutASynchronizationModeThatDeclinedTheOpenAndClose_SkipsIt()
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			TextDocumentSyncKind = TextDocumentSyncKind.None,
			SupportsDidOpenClose = false,
		};

		Assert.IsFalse(await SendChangeAsync(CreateSender(client), CreateDocument()));
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task SendAsync_ForSkippedChanges_WarnsOncePerConnectionGeneration()
	{
		using var logger = new RecordingLogger();
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 1, TextDocumentSyncKind = TextDocumentSyncKind.None };

		DocumentNotificationSender sender = CreateSender(client, logger);
		MirroredDocumentSnapshot document = CreateDocument();

		await SendChangeAsync(sender, document);
		await SendChangeAsync(sender, document);
		await SendChangeAsync(sender, document);

		// The first skip of the generation warns, and the later ones drop to debug so a keystroke does not log a warning.
		Assert.AreEqual(1, CountEntries(logger, LogLevel.Warning));
		Assert.AreEqual(2, CountEntries(logger, LogLevel.Debug));

		client.ConnectionGeneration = 2;

		await SendChangeAsync(sender, document);
		await SendChangeAsync(sender, document);

		Assert.AreEqual(2, CountEntries(logger, LogLevel.Warning));
		Assert.AreEqual(3, CountEntries(logger, LogLevel.Debug));
		Assert.Contains(static message => message.Contains("negotiated no document synchronization mode", StringComparison.Ordinal), logger.Messages);
	}

	[TestMethod]
	public void SendAsync_ForSkippedChangesThatRaceInOneGeneration_WarnsOncePerGeneration()
	{
		const int generations = 200;
		const int senders = 8;

		using var logger = new RecordingLogger();
		using var client = new FakeLanguageServerClient { ConnectionGeneration = 0, TextDocumentSyncKind = TextDocumentSyncKind.None };

		DocumentNotificationSender sender = CreateSender(client, logger);
		MirroredDocumentSnapshot document = CreateDocument();

		// Each round moves the client to a new generation, then releases every sender at once, so all of them skip a change before any warned.
		using var barrier = new Barrier(senders, _ => client.ConnectionGeneration++);

		Thread[] threads =
		[
			.. Enumerable
				.Range(0, senders)
				.Select(_ => new Thread(() =>
				{
					for (int round = 0; round < generations; round++)
					{
						barrier.SignalAndWait();
						SendChangeAsync(sender, document).GetAwaiter().GetResult();
					}
				})),
		];

		foreach (Thread thread in threads)
			thread.Start();

		foreach (Thread thread in threads)
			thread.Join();

		Assert.AreEqual(generations, CountEntries(logger, LogLevel.Warning));
		Assert.AreEqual(generations * (senders - 1), CountEntries(logger, LogLevel.Debug));
	}

	[TestMethod]
	public async Task SendAsync_WithoutAClient_DeliversNothing()
	{
		DocumentNotificationSender sender = CreateSender(client: null);
		MirroredDocumentSnapshot document = CreateDocument();

		Assert.IsFalse(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, document), CancellationToken.None)
		);

		Assert.IsFalse(
			await sender.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, document), CancellationToken.None)
		);

		Assert.IsFalse(await SendChangeAsync(sender, document));
	}

	[TestMethod]
	public async Task SendAsync_WhenTheConnectionFails_PropagatesTheFailureToTheCaller()
	{
		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			SendNotificationHandler = static (_, _, _) => Task.FromException(new IOException("The connection closed.")),
		};

		DocumentNotificationSender sender = CreateSender(client);

		await Assert.ThrowsExactlyAsync<IOException>(() => SendChangeAsync(sender, CreateDocument()));
	}
}
