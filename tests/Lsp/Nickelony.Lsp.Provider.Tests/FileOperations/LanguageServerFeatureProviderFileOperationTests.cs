using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how a host that creates, renames or deletes a file asks the server first, applies its edit and then tells it.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderFileOperationTests
{
	private static readonly FileOperationFilterPayload s_luaFiles = new(
		Scheme: "file",
		new FileOperationPatternPayload("**/*.lua", FileOperationPatternKind.File, Options: null)
	);

	private static FileOperationDescriptor Lua(string name, string? newName = null)
	{
		return new(
			DocumentUri.FromLocalPath(TestPaths.Script(name)),
			IsFolder: false,
			newName is null ? null : DocumentUri.FromLocalPath(TestPaths.Script(newName))
		);
	}

	private static FakeLanguageServerClient CreateClient(NegotiatedFileOperationCapabilities operations)
	{
		var client = new FakeLanguageServerClient { ConnectionGeneration = 1, FileOperations = operations };

		client.SendRequestHandler = static (method, _, _) =>
		{
			object? answer = null;

			if (method == LspMethodNames.WillRenameFiles)
			{
				answer = new WorkspaceEditPayload(
					changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
					{
						[FileUriConversion.FromPath(TestPaths.Script("user.lua"))] =
						[
							new TextEditPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 3)), "new"),
						],
					},

					documentChanges: null
				);
			}

			return Task.FromResult(answer);
		};

		return client;
	}

	private static NegotiatedFileOperationCapabilities Everything { get; } =
		new()
		{
			DidCreate = [s_luaFiles],
			WillCreate = [s_luaFiles],
			DidRename = [s_luaFiles],
			WillRename = [s_luaFiles],
			DidDelete = [s_luaFiles],
			WillDelete = [s_luaFiles],
		};

	[TestMethod]
	public async Task RunFileOperationAsync_ForARename_AsksFirstAppliesTheEditRunsTheOperationAndThenTells()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		var steps = new List<string>();

		await provider.RunFileOperationAsync(
			kind: FileOperationKind.Rename,
			files: [Lua("old.lua", "new.lua")],

			applyEditAsync: (edit, _) =>
			{
				steps.Add($"apply {edit.DocumentEdits.Count}");
				return Task.FromResult(true);
			},

			performAsync: _ =>
			{
				steps.Add("rename");
				return Task.CompletedTask;
			}
		);

		Assert.AreSequenceEqual(["apply 1", "rename"], steps);
		Assert.AreSequenceEqual([LspMethodNames.WillRenameFiles, LspMethodNames.DidRenameFiles], client.GetSentMethodNames());

		JsonElement request = client.GetLastRequestParameters(LspMethodNames.WillRenameFiles).GetProperty("files")[0];

		Assert.AreEqual(FileUriConversion.FromPath(TestPaths.Script("old.lua")), request.GetProperty("oldUri").GetString());
		Assert.AreEqual(FileUriConversion.FromPath(TestPaths.Script("new.lua")), request.GetProperty("newUri").GetString());

		JsonElement notification = client.GetLastNotificationParameters(LspMethodNames.DidRenameFiles).GetProperty("files")[0];
		Assert.AreEqual(FileUriConversion.FromPath(TestPaths.Script("new.lua")), notification.GetProperty("newUri").GetString());
	}

	[TestMethod]
	public async Task RunFileOperationAsync_ForAFileTheFiltersLeaveOut_SendsNothing()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		bool performed = false;

		await provider.RunFileOperationAsync(
			kind: FileOperationKind.Rename,

			files:
			[
				new FileOperationDescriptor(
					DocumentUri.FromLocalPath(TestPaths.Script("notes.txt")),
					NewDocumentUri: DocumentUri.FromLocalPath(TestPaths.Script("memo.txt"))
				),
			],

			applyEditAsync: static (_, _) => Task.FromResult(true),

			performAsync: _ =>
			{
				performed = true;
				return Task.CompletedTask;
			}
		);

		Assert.IsTrue(performed);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task RunFileOperationAsync_ForOnlyTheMatchingFilesOfABatch_SendsThoseFiles()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await provider.DidRunFileOperationAsync(
			FileOperationKind.Delete,
			[Lua("a.lua"), new FileOperationDescriptor(DocumentUri.FromLocalPath(TestPaths.Script("b.txt"))), Lua("c.lua")]
		);

		JsonElement files = client.GetLastNotificationParameters(LspMethodNames.DidDeleteFiles).GetProperty("files");

		Assert.AreEqual(2, files.GetArrayLength());
		Assert.AreEqual(FileUriConversion.FromPath(TestPaths.Script("c.lua")), files[1].GetProperty("uri").GetString());
	}

	[TestMethod]
	public async Task RunFileOperationAsync_ForACreationAndADeletion_UsesTheirOwnMethods()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await provider.RunFileOperationAsync(
			kind: FileOperationKind.Create,
			files: [Lua("a.lua")],
			applyEditAsync: static (_, _) => Task.FromResult(true),
			performAsync: static _ => Task.CompletedTask
		);

		await provider.RunFileOperationAsync(
			kind: FileOperationKind.Delete,
			files: [Lua("a.lua")],
			applyEditAsync: static (_, _) => Task.FromResult(true),
			performAsync: static _ => Task.CompletedTask
		);

		Assert.AreSequenceEqual(
			[LspMethodNames.WillCreateFiles, LspMethodNames.DidCreateFiles, LspMethodNames.WillDeleteFiles, LspMethodNames.DidDeleteFiles],
			client.GetSentMethodNames()
		);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_WhenTheOperationFails_TellsTheServerNothing()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await Assert.ThrowsExactlyAsync<IOException>(() =>
			provider.RunFileOperationAsync(
				kind: FileOperationKind.Create,
				files: [Lua("a.lua")],
				applyEditAsync: static (_, _) => Task.FromResult(true),
				performAsync: static _ => throw new IOException("The disk is full.")
			)
		);

		Assert.AreSequenceEqual([LspMethodNames.WillCreateFiles], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task RunFileOperationAsync_ForAnInvalidArgumentOrACanceledToken_ThrowsBeforeTheOperationRuns()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		bool performed = false;

		Task Perform(CancellationToken cancellationToken)
		{
			performed = true;
			return Task.CompletedTask;
		}

		static Task<bool> Apply(WorkspaceEdit edit, CancellationToken cancellationToken) => Task.FromResult(true);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => provider.RunFileOperationAsync(FileOperationKind.Create, [null!], Apply, Perform));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => provider.RunFileOperationAsync(FileOperationKind.Rename, [Lua("a.lua")], Apply, Perform));
		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
			provider.RunFileOperationAsync((FileOperationKind)99, [Lua("a.lua")], Apply, Perform)
		);

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			provider.RunFileOperationAsync(FileOperationKind.Create, [Lua("a.lua")], Apply, Perform, canceled.Token)
		);

		Assert.IsFalse(performed);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task WillRunFileOperationAsync_WhenTheServerAnswersNull_ReturnsNull()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		Assert.IsNull(await provider.WillRunFileOperationAsync(FileOperationKind.Create, [Lua("a.lua")]));
		Assert.IsNotNull(await provider.WillRunFileOperationAsync(FileOperationKind.Rename, [Lua("old.lua", "new.lua")]));
	}

	[TestMethod]
	public async Task FileOperations_WhenTheServerIsNotReady_SendNothing()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		client.IsReady = false;
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		Assert.IsNull(await provider.WillRunFileOperationAsync(FileOperationKind.Create, [Lua("a.lua")]));
		await provider.DidRunFileOperationAsync(FileOperationKind.Create, [Lua("a.lua")]);

		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task FileOperations_WhenTheServerAskedForNone_SendNothing()
	{
		using FakeLanguageServerClient client = CreateClient(NegotiatedFileOperationCapabilities.None);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		Assert.IsNull(await provider.WillRunFileOperationAsync(FileOperationKind.Rename, [Lua("old.lua", "new.lua")]));
		await provider.DidRunFileOperationAsync(FileOperationKind.Rename, [Lua("old.lua", "new.lua")]);

		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task FileOperations_ForAnInvalidArgument_Throw()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => provider.WillRunFileOperationAsync(FileOperationKind.Create, null!));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => provider.DidRunFileOperationAsync(FileOperationKind.Rename, [Lua("a.lua")]));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => provider.DidRunFileOperationAsync(FileOperationKind.Create, [null!]));
		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => provider.DidRunFileOperationAsync((FileOperationKind)99, [Lua("a.lua")]));
	}

	[TestMethod]
	public async Task DidRunFileOperationAsync_WhenTheConnectionFails_StillCompletes()
	{
		using FakeLanguageServerClient client = CreateClient(Everything);
		client.SendNotificationHandler = static (_, _, _) => throw new IOException("The pipe is closed.");
		using LanguageServerFeatureProvider provider = TestProviders.Create(workspaceRootFolderPaths: [TestPaths.Root], client);

		await provider.DidRunFileOperationAsync(FileOperationKind.Create, [Lua("a.lua")]);
	}
}
