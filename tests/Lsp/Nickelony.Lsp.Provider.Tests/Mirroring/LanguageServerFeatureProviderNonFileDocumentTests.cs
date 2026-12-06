using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a provider whose profile serves a scheme other than <c>file</c>, through a fake server that records
/// the wire traffic.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderNonFileDocumentTests
{
	private const string DidOpen = "textDocument/didOpen";
	private const string DidChange = "textDocument/didChange";
	private const string DidSave = "textDocument/didSave";
	private const string DidClose = "textDocument/didClose";
	private const string Content = "local value = 1";

	private static readonly string s_workspaceRoot = TestPaths.Root;
	private static readonly string s_filePath = TestPaths.Script("test.test");

	private static readonly DocumentUri s_untitled = TestDocumentUris.NonFile;
	private static readonly DocumentUri s_otherUntitled = DocumentUri.Untitled("Untitled-2");

	private static readonly LanguageServerProfile s_servesUntitled = TestProviders.Profile with { DocumentSchemes = ["file", "untitled"] };

	private static DocumentUri FileUri => TestDocumentUris.Of(s_filePath);

	// The tests of the wire traffic read the synchronization messages alone, so the server advertises no feature whose refresh would add requests.
	private static FakeStatefulLanguageServerClient CreateClient() => new() { SupportsSemanticTokensFull = false, SupportsDidSave = true };

	private static LanguageServerFeatureProvider CreateProvider(FakeStatefulLanguageServerClient client, LanguageServerProfile? profile = null) =>
		TestProviders.Create([s_workspaceRoot], client, profile: profile ?? s_servesUntitled);

	private static string UriOfLast(FakeStatefulLanguageServerClient client, string method) =>
		client.GetLastNotificationParameters(method).GetProperty("textDocument").GetProperty("uri").GetString()!;

	private static string[] SynchronizationMethods(FakeStatefulLanguageServerClient client) =>
		[.. client.GetSentMethodNames().Where(static method => method.StartsWith("textDocument/did", StringComparison.Ordinal))];

	private static PublishDiagnosticsParams PublishFor(string uri, string message)
	{
		return new(
			uri,
			1,

			[
				new DiagnosticPayload(
					Range: new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 5)),
					Severity: Protocol.DiagnosticSeverity.Warning,
					message,
					Source: "test",
					Code: null
				),
			]
		);
	}

	[TestMethod]
	public async Task OpenUpdateSaveAndClose_OfAnUntitledDocument_ReachTheServerUnderItsUri()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		provider.OpenDocument(s_untitled, Content, documentVersion: 5);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		JsonElement opened = client.GetLastNotificationParameters(DidOpen).GetProperty("textDocument");

		Assert.AreEqual("untitled:Untitled-1", opened.GetProperty("uri").GetString());
		Assert.AreEqual("test", opened.GetProperty("languageId").GetString());
		Assert.AreEqual(Content, opened.GetProperty("text").GetString());

		provider.UpdateDocument(s_untitled, "local value = 2");

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidChange, 1, TestPolling.DefaultTimeout));
		Assert.AreEqual("untitled:Untitled-1", UriOfLast(client, DidChange));

		provider.MarkDocumentSaved(s_untitled);

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSave, 1, TestPolling.DefaultTimeout));
		Assert.AreEqual("untitled:Untitled-1", UriOfLast(client, DidSave));

		provider.CloseDocument(s_untitled);

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));
		Assert.AreEqual("untitled:Untitled-1", UriOfLast(client, DidClose));

		Assert.AreSequenceEqual([DidOpen, DidChange, DidSave, DidClose], SynchronizationMethods(client));
		Assert.IsFalse(provider.Composition.Documents.IsTracked(s_untitled));
	}

	[TestMethod]
	public async Task GetHoverAsync_ForAnUntitledDocument_SynchronizesItAndNamesItByItsUri()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		client.HoverResponse = JsonSerializer.SerializeToElement(new { contents = new { kind = "markdown", value = "Hover docs." } });

		HoverInformation? hover = await provider.GetHoverAsync(new HoverRequest(s_untitled, Content, 0), TestContext.CancellationToken);

		Assert.AreEqual("Hover docs.", hover?.Content.Value);
		Assert.AreSequenceEqual([DidOpen, "textDocument/hover"], client.GetSentMethodNames());
		Assert.AreEqual("untitled:Untitled-1", UriOfLast(client, DidOpen));

		Assert.AreEqual(
			"untitled:Untitled-1",
			client.GetLastRequestParameters("textDocument/hover").GetProperty("textDocument").GetProperty("uri").GetString()
		);
	}

	[TestMethod]
	public async Task GetHoverAsync_ForAnUntitledDocumentTheProfileDoesNotServe_SendsNothing()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, TestProviders.Profile);

		HoverInformation? hover = await provider.GetHoverAsync(new HoverRequest(s_untitled, Content, 0), TestContext.CancellationToken);

		Assert.IsNull(hover);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetDefinitionAsync_ToADocumentThatIsNoFile_ReturnsItsUriWithoutALocalPath()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		client.DefinitionResponse = JsonSerializer.SerializeToElement(
			new { uri = "untitled:Untitled-2", range = new { start = new { line = 1, character = 2 }, end = new { line = 1, character = 6 } } }
		);

		DefinitionLocation? definition = await provider.GetDefinitionAsync(
			filePath: s_filePath,
			documentText: Content,
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsNotNull(definition);
		Assert.AreEqual("untitled:Untitled-2", definition.DocumentUri!.ToString());
		Assert.IsNull(definition.DocumentUri.LocalPath);
		Assert.AreEqual(new TextPosition(1, 2), definition.TargetRange.Start);
	}

	[TestMethod]
	public async Task DiagnosticsPublished_ForATrackedUntitledDocument_ReachItsRecordAndTheEvent()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		var raised = new List<DiagnosticsChangedEventArgs>();

		provider.DiagnosticsChanged += (_, eventArgs) => raised.Add(eventArgs);

		provider.OpenDocument(s_untitled, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		client.PublishDiagnostics(PublishFor("untitled:Untitled-1", "tracked warning"));
		client.PublishDiagnostics(PublishFor("untitled:Untitled-2", "untracked warning"));

		DiagnosticsChangedEventArgs eventArguments = Assert.ContainsSingle(raised);

		Assert.AreEqual("untitled:Untitled-1", eventArguments.DocumentUri.ToString());
		Assert.AreEqual("tracked warning", Assert.ContainsSingle(eventArguments.Diagnostics).Message);
		Assert.AreEqual("tracked warning", Assert.ContainsSingle(provider.GetDiagnostics(s_untitled).Diagnostics).Message);
		Assert.IsEmpty(provider.GetDiagnostics(s_otherUntitled).Diagnostics);
	}

	[TestMethod]
	public async Task RenameDocument_FromAnUntitledDocumentToAFile_ClosesTheOldUriAndOpensTheNewOneWithTheFullText()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		provider.OpenDocument(s_untitled, Content, documentVersion: 3);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(oldDocumentUri: s_untitled, newDocumentUri: FileUri, documentText: "local value = 2", documentVersion: 4);

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 2, TestPolling.DefaultTimeout));

		Assert.AreSequenceEqual([DidOpen, DidClose, DidOpen], SynchronizationMethods(client));
		Assert.AreEqual("untitled:Untitled-1", UriOfLast(client, DidClose));

		JsonElement reopened = client.GetLastNotificationParameters(DidOpen).GetProperty("textDocument");

		Assert.AreEqual(FileUri.ToString(), reopened.GetProperty("uri").GetString());
		Assert.AreEqual("local value = 2", reopened.GetProperty("text").GetString());

		Assert.IsFalse(provider.Composition.Documents.IsTracked(s_untitled));
		Assert.IsTrue(provider.Composition.Documents.IsTracked(FileUri));
	}

	[TestMethod]
	public async Task RenameDocument_FromAFileToAnUntitledDocument_ClosesTheOldUriAndOpensTheNewOneWithTheFullText()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		provider.OpenDocument(FileUri, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(FileUri, s_untitled, Content);

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 2, TestPolling.DefaultTimeout));

		Assert.AreSequenceEqual([DidOpen, DidClose, DidOpen], SynchronizationMethods(client));
		Assert.AreEqual(FileUri.ToString(), UriOfLast(client, DidClose));
		Assert.AreEqual("untitled:Untitled-1", UriOfLast(client, DidOpen));
		Assert.AreEqual(Content, client.GetLastNotificationParameters(DidOpen).GetProperty("textDocument").GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task RenameDocument_BetweenTwoUntitledDocuments_IsACloseAndAnOpenNeverAChange()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		provider.OpenDocument(s_untitled, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(s_untitled, s_otherUntitled, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 2, TestPolling.DefaultTimeout));

		Assert.AreSequenceEqual([DidOpen, DidClose, DidOpen], SynchronizationMethods(client));
		Assert.AreEqual("untitled:Untitled-2", UriOfLast(client, DidOpen));
	}

	[TestMethod]
	public async Task RenameDocument_FromASchemeTheProfileDoesNotServeIntoAFile_OpensTheFile()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, TestProviders.Profile);

		provider.RenameDocument(oldDocumentUri: s_untitled, newDocumentUri: FileUri, documentText: Content, documentVersion: 2);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		JsonElement opened = client.GetLastNotificationParameters(DidOpen).GetProperty("textDocument");

		Assert.AreEqual(FileUri.ToString(), opened.GetProperty("uri").GetString());
		Assert.AreEqual(Content, opened.GetProperty("text").GetString());

		// The open holds one lease, so the close that the host sends for the file ends it.
		provider.CloseDocument(FileUri);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));

		Assert.AreSequenceEqual([DidOpen, DidClose], SynchronizationMethods(client));
	}

	[TestMethod]
	public async Task RenameDocument_OutOfTheServedSchemesForADocumentOpenedTwice_ClosesTheFileAndReleasesBothLeases()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, TestProviders.Profile);

		provider.OpenDocument(FileUri, Content);
		provider.OpenDocument(FileUri, Content);

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(FileUri, s_untitled, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));

		await provider.WaitForBackgroundTasksAsync();

		// The host's later closes name the unserved URI and are ignored, so the lease of each open must go with the rename.
		Assert.AreSequenceEqual([DidOpen, DidClose], SynchronizationMethods(client));
		Assert.IsFalse(provider.Composition.Documents.IsTracked(FileUri));
	}

	[TestMethod]
	public async Task RenameDocument_FromAFileIntoASchemeTheProfileDoesNotServe_ClosesTheFile()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, TestProviders.Profile);

		provider.OpenDocument(FileUri, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(FileUri, s_untitled, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreSequenceEqual([DidOpen, DidClose], SynchronizationMethods(client));
		Assert.AreEqual(FileUri.ToString(), UriOfLast(client, DidClose));
		Assert.IsFalse(provider.Composition.Documents.IsTracked(FileUri));
		Assert.IsFalse(provider.Composition.Documents.IsTracked(s_untitled));
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WithAnEditToAnUntrackedDocumentThatIsNoFile_FailsClosed()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		client.RenameResponse = EditTo("untitled:Untitled-2");

		RenameResult result = await provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: FileUri, documentText: Content, symbolOffset: 6, newName: "renamed"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(RenameResult.NothingToChange(), result);
		Assert.AreSequenceEqual([DidOpen, "textDocument/rename"], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WithAnEditToATrackedDocumentThatIsNoFile_ReturnsTheEditWithItsUri()
	{
		using FakeStatefulLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client);

		provider.OpenDocument(s_otherUntitled, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		client.RenameResponse = EditTo("untitled:Untitled-2");

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: FileUri, documentText: Content, symbolOffset: 6, newName: "renamed"),
			TestContext.CancellationToken
		)).Edit;

		TextDocumentEdit documentEdit = Assert.ContainsSingle(edit?.DocumentEdits ?? []);

		Assert.AreEqual("untitled:Untitled-2", documentEdit.DocumentUri.ToString());
		Assert.IsNull(documentEdit.DocumentUri.LocalPath);
		Assert.AreEqual("renamed", Assert.ContainsSingle(documentEdit.TextEdits).NewText);
	}

	[TestMethod]
	public async Task OpeningAnUntitledDocument_CreatesNoWatchAndForwardsNoFileChange()
	{
		var watchers = new RecordingFileWatcherFactory();

		using FakeStatefulLanguageServerClient client = CreateClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [s_workspaceRoot],
			client,
			workspaceFileWatcherFactory: watchers.Factory,
			profile: s_servesUntitled
		);

		provider.OpenDocument(FileUri, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpen, 1, TestPolling.DefaultTimeout));

		int creationsBefore = watchers.Creations.Count;

		provider.OpenDocument(s_untitled, Content);
		provider.UpdateDocument(s_untitled, "local value = 2");
		provider.CloseDocument(s_untitled);

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidClose, 1, TestPolling.DefaultTimeout));
		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(creationsBefore, watchers.Creations.Count);
		Assert.AreEqual(0, client.GetSentMethodCount("workspace/didChangeWatchedFiles"));
	}

	private static JsonElement EditTo(string uri)
	{
		return JsonSerializer.SerializeToElement(
			new
			{
				documentChanges = new object[]
				{
					new
					{
						textDocument = new { uri },

						edits = new object[]
						{
							new
							{
								range = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 11 } },
								newText = "renamed",
							},
						},
					},
				},
			}
		);
	}

	public required TestContext TestContext { get; set; }
}
