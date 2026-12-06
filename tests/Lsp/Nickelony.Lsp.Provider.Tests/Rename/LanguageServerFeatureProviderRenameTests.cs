using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the rename request through the framework pipeline.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRenameTests
{
	private const string VersionedContent = "local a = 1\nprint(a)";
	private const string TypedContent = "local a = 1\nprint(a) -- typed";

	private static readonly string s_versionedWorkspaceRoot = Path.Combine(Path.GetTempPath(), "ls-provider-rename-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_versionedFilePath = Path.Combine(s_versionedWorkspaceRoot, "Scripts", "test.test");

	private static readonly TimeSpan s_waitTimeout = TimeSpan.FromSeconds(10);

	[TestMethod]
	public async Task RenameSymbolAsync_WhenUnsupported_IsUnsupportedAndSendsNoRename()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsRename = false };
		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		RenameResult result = await provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(filePath), documentText: "local value = 1", symbolOffset: 6, newName: "renamed"),
			TestContext.CancellationToken
		);

		// The capability gate runs before document synchronization, so an unsupported request
		// produces no traffic at all.
		Assert.AreEqual(RenameResult.Unsupported(), result);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task RenameSymbolAsync_WhitespaceNewName_IsRejectedWithoutAMessageAndSendsNothing()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		RenameResult result = await provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(filePath), documentText: "local value = 1", symbolOffset: 6, newName: "   "),
			TestContext.CancellationToken
		);

		Assert.AreEqual(RenameResult.Rejected(), result);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task RenameSymbolAsync_ADocumentThatIsNoFile_IsUnsupportedAndSendsNothing()
	{
		string workspaceRoot = TestPaths.Root;

		string filePath = TestDocumentUris.NonFile.ToString();

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		RenameResult result = await provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: TestDocumentUris.Of(filePath), documentText: "local value = 1", symbolOffset: 6, newName: "renamed"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(RenameResult.Unsupported(), result);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task RenameSymbolAsync_ReturnsWorkspaceEditFromTypedResponse()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = target\r\nprint(target)";
		string secondPath = TestPaths.Script("other.test");

		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsRename = true,

			RenameResponse = JsonSerializer.SerializeToElement(
				new
				{
					changes = new Dictionary<string, object[]>
					{
						[new Uri(filePath).AbsoluteUri] =
						[
							new
							{
								range = new { start = new { line = 0, character = 14 }, end = new { line = 0, character = 20 } },
								newText = "renamed",
							},
						],
					},

					documentChanges = new object[]
					{
						new
						{
							textDocument = new { uri = new Uri(secondPath).AbsoluteUri },

							edits = new object[]
							{
								new
								{
									range = new { start = new { line = 1, character = 6 }, end = new { line = 1, character = 12 } },
									newText = "renamed",
								},
							},
						},
					},
				}
			),
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		WorkspaceEdit? workspaceEdit = (await provider.GetRenameEditsAsync(
			new RenameRequest(
				documentUri: TestDocumentUris.Of(filePath),
				documentText: content,
				symbolOffset: content.OffsetAt(new TextPosition(0, 14)),
				newName: "renamed"
			),

			TestContext.CancellationToken
		)).Edit;

		// The fake response populates both alternative edit representations; the structured
		// documentChanges list wins so a real server's response cannot be applied twice.
		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(secondPath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual("renamed", workspaceEdit.DocumentEdits[0].TextEdits[0].NewText);

		JsonElement parameters = client.GetLastRequestParameters("textDocument/rename");

		Assert.AreEqual(new Uri(filePath).AbsoluteUri, parameters.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual("renamed", parameters.GetProperty("newName").GetString());

		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/rename"], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WhenTheServerRenamesAFileToo_ReturnsTheOperationOnlyToAHostThatAppliesResourceOperations()
	{
		string filePath = TestPaths.Script("test.test");
		string renamedPath = TestPaths.Script("renamed.test");

		const string content = "local value = target";

		JsonElement response = JsonSerializer.SerializeToElement(
			new
			{
				documentChanges = new object[]
				{
					new
					{
						textDocument = new { uri = new Uri(filePath).AbsoluteUri },

						edits = new object[]
						{
							new
							{
								range = new { start = new { line = 0, character = 14 }, end = new { line = 0, character = 20 } },
								newText = "renamed",
							},
						},
					},

					new
					{
						kind = "rename",
						oldUri = new Uri(filePath).AbsoluteUri,
						newUri = new Uri(renamedPath).AbsoluteUri,
						options = new { overwrite = true },
					},
				},
			}
		);

		FakeStatefulLanguageServerClient CreateClient() => new() { SupportsRename = true, RenameResponse = response };

		var request = new RenameRequest(
			documentUri: TestDocumentUris.Of(filePath),
			documentText: content,
			symbolOffset: content.OffsetAt(new TextPosition(0, 14)),
			newName: "renamed"
		);

		using FakeStatefulLanguageServerClient plainClient = CreateClient();
		using LanguageServerFeatureProvider plain = TestProviders.Create([TestPaths.Root], plainClient);

		Assert.AreEqual(RenameResult.FileOperationsWithheld(), await plain.GetRenameEditsAsync(request, TestContext.CancellationToken));

		using FakeStatefulLanguageServerClient applyingClient = CreateClient();

		using LanguageServerFeatureProvider applying = TestProviders.Create(
			[TestPaths.Root],
			applyingClient,
			new LanguageServerFeatureProviderOptions { ApplyResourceOperations = true }
		);

		WorkspaceEdit? workspaceEdit = (await applying.GetRenameEditsAsync(request, TestContext.CancellationToken)).Edit;

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(2, workspaceEdit.Changes);
		Assert.AreEqual("renamed", Assert.IsInstanceOfType<TextDocumentEdit>(workspaceEdit.Changes[0]).TextEdits[0].NewText);

		RenameFile rename = Assert.IsInstanceOfType<RenameFile>(workspaceEdit.Changes[1]);

		Assert.AreEqual(TestDocumentUris.Of(renamedPath).ToString(), rename.NewDocumentUri.ToString());
		Assert.IsTrue(rename.Overwrite);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_ForTheTextTheHostNumbered_StatesTheHostVersion()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(Answer(serverVersion: 1));
		await OpenAsync(provider, client, documentVersion: 7);

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(VersionedRequest(VersionedContent), CancellationToken.None)).Edit;

		Assert.AreEqual(7L, Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_ForADocumentTheHostMovedWhileTheServerWorked_StatesTheVersionOfTheTextTheServerEdited()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		client.SendRequestHandler = async (_, _, _) =>
		{
			// The user's typing reaches the host's store, and the host mirrors it to the provider, while the server computes the rename.
			provider.UpdateDocument(TestDocumentUris.Of(s_versionedFilePath), TypedContent, documentVersion: 8);

			Assert.IsTrue(await client.WaitForMethodCountAsync(LspMethodNames.DidChange, expectedCount: 1, s_waitTimeout));

			return Answer(serverVersion: 1);
		};

		await OpenAsync(provider, client, documentVersion: 7);

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(VersionedRequest(VersionedContent), CancellationToken.None)).Edit;

		// The edit addresses the text of version 7, so an applier that holds version 8 refuses it.
		TextDocumentEdit documentEdit = Assert.ContainsSingle(edit?.DocumentEdits ?? []);

		Assert.AreEqual(7L, documentEdit.Version);
		Assert.AreEqual(8L, provider.Composition.Context.Documents.GetHostVersion(s_versionedFilePath, version: 2));
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_ForTextTheRequestSynchronizedWithoutAHostVersion_StatesAVersionNoTextHolds()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(Answer(serverVersion: 2));
		await OpenAsync(provider, client, documentVersion: 7);

		// The editor holds typing that the host has not published, so the request sends text that has no host version.
		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(VersionedRequest(TypedContent), CancellationToken.None)).Edit;

		Assert.AreEqual(long.MinValue, Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_ForADocumentTheHostOpenedWithoutAVersion_StatesNoVersion()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(Answer(serverVersion: 1));
		await OpenAsync(provider, client, documentVersion: null);

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(VersionedRequest(VersionedContent), CancellationToken.None)).Edit;

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_WhenTheServerStatesNoVersion_StatesNoVersion()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(Answer(serverVersion: null));
		await OpenAsync(provider, client, documentVersion: 7);

		WorkspaceEdit? edit = (await provider.GetRenameEditsAsync(VersionedRequest(VersionedContent), CancellationToken.None)).Edit;

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public async Task RenameDocument_StatesTheHostVersionOfTheMovedText()
	{
		string newPath = Path.Combine(s_versionedWorkspaceRoot, "Scripts", "moved.test");

		using FakeLanguageServerClient client = CreateVersionedClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		await OpenAsync(provider, client, documentVersion: 7);

		provider.RenameDocument(
			oldDocumentUri: TestDocumentUris.Of(s_versionedFilePath),
			newDocumentUri: TestDocumentUris.Of(newPath),
			documentText: VersionedContent,
			documentVersion: 9
		);

		await TestPolling.UntilAsync(() => provider.Composition.Context.Documents.GetHostVersion(newPath, version: 1) == 9L, s_waitTimeout);
	}

	[TestMethod]
	public async Task ANullAnswer_IsNothingToChange_NotAFailure()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(null);

		Assert.AreEqual(RenameResult.NothingToChange(), await RenameAsync(client, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ARejection_IsRejectedAndCarriesTheMessageOfTheServer()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();

		client.SendRequestHandler = (_, _, _) =>
			throw new LanguageServerResponseErrorException(errorCode: -32602, message: "The new name is not a valid identifier", innerException: null);

		Assert.AreEqual(RenameResult.Rejected("The new name is not a valid identifier"), await RenameAsync(client, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ARejectionOfAMissingMethod_IsUnsupported()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();

		client.SendRequestHandler = (_, _, _) =>
			throw new LanguageServerResponseErrorException(errorCode: -32601, message: "Unhandled method", innerException: null);

		Assert.AreEqual(RenameResult.Unsupported(), await RenameAsync(client, TestContext.CancellationToken));
	}

	[TestMethod]
	[DataRow(-32801)]
	[DataRow(-32800)]
	public async Task ARequestTheServerDropped_IsFailed(int errorCode)
	{
		using FakeLanguageServerClient client = CreateVersionedClient();

		client.SendRequestHandler = (_, _, _) =>
			throw new LanguageServerResponseErrorException(errorCode, message: "Content modified", innerException: null);

		Assert.AreEqual(RenameResult.Failed(), await RenameAsync(client, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ARequestNobodyAnswered_IsFailed()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		client.SendRequestHandler = (_, _, _) => throw new OperationCanceledException();

		Assert.AreEqual(RenameResult.Failed(), await RenameAsync(client, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ACanceledToken_IsCanceled_AndSendsNothing()
	{
		using FakeLanguageServerClient client = CreateVersionedClient();
		client.SendRequestHandler = (_, _, _) => Task.FromResult<object?>(null);

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		Assert.AreEqual(RenameResult.Canceled(), await RenameAsync(client, cancellation.Token));
		Assert.DoesNotContain(LspMethodNames.Rename, client.GetSentMethodNames());
	}

	private static async Task<RenameResult> RenameAsync(FakeLanguageServerClient client, CancellationToken cancellationToken)
	{
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_versionedWorkspaceRoot], client);

		return await provider.GetRenameEditsAsync(VersionedRequest(VersionedContent), cancellationToken).ConfigureAwait(false);
	}

	private static FakeLanguageServerClient CreateVersionedClient() => new() { IsReady = false, SupportsRename = true };

	// The rename answer of a server that edited the version of the document it states.
	private static WorkspaceEditPayload Answer(int? serverVersion)
	{
		return TestPayloads.Deserialize<WorkspaceEditPayload>(
			new
			{
				documentChanges = new[]
				{
					new
					{
						textDocument = new { uri = new Uri(s_versionedFilePath).AbsoluteUri, version = serverVersion },

						edits = new[]
						{
							new { range = new { start = new { line = 0, character = 6 }, end = new { line = 0, character = 7 } }, newText = "b" },
						},
					},
				},
			}
		);
	}

	private static RenameRequest VersionedRequest(string documentText) =>
		new(documentUri: TestDocumentUris.Of(s_versionedFilePath), documentText, symbolOffset: 6, newName: "b");

	// The host opens the document before the user asks for the rename, so the request finds the text the host numbered.
	private static async Task OpenAsync(LanguageServerFeatureProvider provider, FakeLanguageServerClient client, long? documentVersion)
	{
		provider.OpenDocument(TestDocumentUris.Of(s_versionedFilePath), VersionedContent, documentVersion);
		Assert.IsTrue(await client.WaitForMethodCountAsync(LspMethodNames.DidOpen, expectedCount: 1, s_waitTimeout));
	}

	public required TestContext TestContext { get; set; }
}
