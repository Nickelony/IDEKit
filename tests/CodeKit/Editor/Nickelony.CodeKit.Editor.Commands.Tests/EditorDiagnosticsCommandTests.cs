using System.Text.Json;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the queries that read the diagnostics of a document and of the workspace: the document that is not open,
/// the version the answer names, the order and the cut, and the folders that bound the paths.
/// </summary>
[TestClass]
public sealed class EditorDiagnosticsCommandTests
{
	private static readonly string s_openPath = TestPaths.Script("open.lua");
	private static readonly string s_closedPath = TestPaths.Script("closed.lua");
	private static readonly string s_otherPath = TestPaths.Script("other.lua");

	private static readonly DocumentUri s_open = TestDocumentUris.Of(s_openPath);
	private static readonly DocumentUri s_closed = TestDocumentUris.Of(s_closedPath);
	private static readonly DocumentUri s_other = TestDocumentUris.Of(s_otherPath);

	private static ContextDiagnostic Problem(
		int line,
		int character,
		int endCharacter,
		string message = "problem",
		DiagnosticSeverity severity = DiagnosticSeverity.Warning
	)
	{
		return new(
			severity,
			message,
			Code: null,
			Source: null,
			Range: new TextPositionRange(new TextPosition(line, character), new TextPosition(line, endCharacter))
		);
	}

	[TestMethod]
	public void CreateCommands_WithoutADiagnosticsHook_LeavesTheDiagnosticsCommandsOut()
	{
		using var without = new EditorCommandTestHost();
		using var documentOnly = new EditorCommandTestHost(readDiagnostics: (_, _) => Task.FromResult<DocumentDiagnostics?>(null));
		using var workspaceOnly = new EditorCommandTestHost(readWorkspaceDiagnostics: _ => Task.FromResult<IReadOnlyList<DocumentDiagnostics>>([]));

		Assert.IsFalse(without.Descriptors.Any(command => command.Id.Contains("iagnostics", StringComparison.Ordinal)));

		Assert.AreSequenceEqual(
			["editor.getDiagnostics"],
			[.. documentOnly.Descriptors.Select(command => command.Id).Where(id => id.Contains("iagnostics", StringComparison.Ordinal))]
		);

		Assert.AreSequenceEqual(
			["editor.getWorkspaceDiagnostics"],
			[.. workspaceOnly.Descriptors.Select(command => command.Id).Where(id => id.Contains("iagnostics", StringComparison.Ordinal))]
		);

		Assert.IsTrue(
			documentOnly
				.Descriptors.Concat(workspaceOnly.Descriptors)
				.Where(command => command.Id.Contains("iagnostics", StringComparison.Ordinal))
				.All(command => command.Kind == CommandKind.Query)
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_OfADocumentThatIsNotOpen_AnswersWhatTheHostHoldsWithNoVersion()
	{
		DocumentUri? asked = null;

		using var host = new EditorCommandTestHost(
			readDiagnostics: (uri, _) =>
			{
				asked = uri;

				return Task.FromResult<DocumentDiagnostics?>(
					new DocumentDiagnostics(
						DocumentUri: uri,
						IsOpen: false,
						Version: null,
						Diagnostics: [Problem(line: 4, character: 2, endCharacter: 7, message: "unused", severity: DiagnosticSeverity.Hint)]
					)
				);
			}
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDiagnostics", new { path = s_closedPath }));

		Assert.IsTrue(TestPaths.IdentityPolicy.Comparer.Equals(s_closed, asked!));
		Assert.AreEqual(s_closedPath, answer.GetProperty("path").GetString());
		Assert.IsFalse(answer.GetProperty("isOpen").GetBoolean());
		Assert.AreEqual(JsonValueKind.Null, answer.GetProperty("version").ValueKind);
		Assert.AreEqual(1, answer.GetProperty("total").GetInt32());
		Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());

		JsonElement diagnostic = answer.GetProperty("diagnostics")[0];

		Assert.AreEqual("hint", diagnostic.GetProperty("severity").GetString(), ignoreCase: true);
		Assert.AreEqual("unused", diagnostic.GetProperty("message").GetString());
		Assert.AreEqual(4, diagnostic.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(7, diagnostic.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task GetDiagnostics_OfAnOpenDocument_NamesTheVersionTheyWereComputedFor()
	{
		using var host = new EditorCommandTestHost(
			readDiagnostics: (uri, _) =>
				Task.FromResult<DocumentDiagnostics?>(new DocumentDiagnostics(DocumentUri: uri, IsOpen: true, Version: 7, Diagnostics: []))
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDiagnostics", new { path = s_openPath }));

		Assert.IsTrue(answer.GetProperty("isOpen").GetBoolean());
		Assert.AreEqual(7, answer.GetProperty("version").GetInt64());
		Assert.AreEqual(0, answer.GetProperty("total").GetInt32());
		Assert.AreEqual(0, answer.GetProperty("diagnostics").GetArrayLength());
	}

	[TestMethod]
	public async Task GetDiagnostics_WithNoPath_ReadsTheActiveDocument()
	{
		var active = new FakeContextDocument(s_open, "text") { IsActive = true };
		DocumentUri? asked = null;

		using var host = new EditorCommandTestHost(
			documents: [active],

			readDiagnostics: (uri, _) =>
			{
				asked = uri;
				return Task.FromResult<DocumentDiagnostics?>(new DocumentDiagnostics(DocumentUri: uri, IsOpen: true, Version: 1, Diagnostics: []));
			}
		);

		EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDiagnostics"));

		Assert.IsTrue(TestPaths.IdentityPolicy.Comparer.Equals(s_open, asked!));
	}

	[TestMethod]
	public async Task GetDiagnostics_WithNoPathAndNoActiveDocument_IsUnavailable()
	{
		using var host = new EditorCommandTestHost(
			readDiagnostics: (uri, _) =>
				Task.FromResult<DocumentDiagnostics?>(new DocumentDiagnostics(DocumentUri: uri, IsOpen: true, Version: 1, Diagnostics: []))
		);

		CommandRunResult result = await host.RunAsync("editor.getDiagnostics");

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("Open a document", result.Message!);
	}

	[TestMethod]
	public async Task GetDiagnostics_SortsByPositionAndCutsToMaxCountWhileTotalStaysTheFullCount()
	{
		ContextDiagnostic[] unsorted =
		[
			Problem(line: 3, character: 0, endCharacter: 1, message: "c"),
			Problem(line: 0, character: 5, endCharacter: 6, message: "b"),
			Problem(line: 0, character: 1, endCharacter: 2, message: "a"),
		];

		using var host = new EditorCommandTestHost(
			readDiagnostics: (uri, _) =>
				Task.FromResult<DocumentDiagnostics?>(new DocumentDiagnostics(DocumentUri: uri, IsOpen: true, Version: 2, Diagnostics: unsorted))
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getDiagnostics", new { path = s_openPath, maxCount = 2 }));

		Assert.AreEqual(3, answer.GetProperty("total").GetInt32());
		Assert.IsTrue(answer.GetProperty("truncated").GetBoolean());

		Assert.AreSequenceEqual(
			["a", "b"],
			[.. answer.GetProperty("diagnostics").EnumerateArray().Select(item => item.GetProperty("message").GetString())]
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_AHostThatHasNoAnswer_IsUnavailable()
	{
		using var host = new EditorCommandTestHost(readDiagnostics: (_, _) => Task.FromResult<DocumentDiagnostics?>(null));

		CommandRunResult result = await host.RunAsync("editor.getDiagnostics", new { path = s_closedPath });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains(s_closedPath, result.Message!);
	}

	[TestMethod]
	public async Task GetDiagnostics_ANegativeCount_IsRefusedBeforeTheHostIsAsked()
	{
		int asked = 0;

		using var host = new EditorCommandTestHost(
			readDiagnostics: (uri, _) =>
			{
				asked++;
				return Task.FromResult<DocumentDiagnostics?>(null);
			}
		);

		CommandRunResult result = await host.RunAsync("editor.getDiagnostics", new { path = s_openPath, maxCount = -1 });

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public async Task GetDiagnostics_APathOutsideTheWorkspaceFolders_IsRefusedBeforeTheHostIsAsked()
	{
		int asked = 0;

		using var host = new EditorCommandTestHost(
			new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] },

			readDiagnostics: (uri, _) =>
			{
				asked++;
				return Task.FromResult<DocumentDiagnostics?>(null);
			}
		);

		CommandRunResult result = await host.RunAsync("editor.getDiagnostics", new { path = Path.Combine(TestPaths.SecondaryRoot, "x.lua") });

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.Contains("outside the workspace folders", result.Message!);
		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public async Task GetWorkspaceDiagnostics_ListsTheDocumentsThatHaveSomeInPathOrderOpenOrNot()
	{
		DocumentDiagnostics[] all =
		[
			new(DocumentUri: s_open, IsOpen: true, Version: 3, Diagnostics: [Problem(line: 0, character: 0, endCharacter: 1, message: "second")]),

			new(
				DocumentUri: s_closed,
				IsOpen: false,
				Version: null,
				Diagnostics: [Problem(line: 2, character: 0, endCharacter: 4, message: "first")]
			),

			new(DocumentUri: s_other, IsOpen: false, Version: null, Diagnostics: []),
		];

		using var host = new EditorCommandTestHost(readWorkspaceDiagnostics: _ => Task.FromResult<IReadOnlyList<DocumentDiagnostics>>(all));

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getWorkspaceDiagnostics"));

		Assert.AreEqual(2, answer.GetProperty("totalFiles").GetInt32());
		Assert.AreEqual(2, answer.GetProperty("totalDiagnostics").GetInt32());
		Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());

		JsonElement files = answer.GetProperty("files");

		Assert.AreSequenceEqual([s_closedPath, s_openPath], [.. files.EnumerateArray().Select(file => file.GetProperty("path").GetString())]);
		Assert.IsFalse(files[0].GetProperty("isOpen").GetBoolean());
		Assert.IsTrue(files[1].GetProperty("isOpen").GetBoolean());
		Assert.AreEqual(3, files[1].GetProperty("version").GetInt64());
		Assert.AreEqual("first", files[0].GetProperty("diagnostics")[0].GetProperty("message").GetString());
	}

	[TestMethod]
	public async Task GetWorkspaceDiagnostics_CutsToMaxCountInAllAndReportsTheFullCounts()
	{
		DocumentDiagnostics[] all =
		[
			new(DocumentUri: s_closed, IsOpen: false, Version: null, Diagnostics: [Problem(0, 0, 1), Problem(1, 0, 1)]),
			new(DocumentUri: s_open, IsOpen: true, Version: 1, Diagnostics: [Problem(0, 0, 1), Problem(1, 0, 1), Problem(2, 0, 1)]),
			new(DocumentUri: s_other, IsOpen: false, Version: null, Diagnostics: [Problem(0, 0, 1)]),
		];

		using var host = new EditorCommandTestHost(readWorkspaceDiagnostics: _ => Task.FromResult<IReadOnlyList<DocumentDiagnostics>>(all));

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getWorkspaceDiagnostics", new { maxCount = 3 }));

		Assert.AreEqual(3, answer.GetProperty("totalFiles").GetInt32());
		Assert.AreEqual(6, answer.GetProperty("totalDiagnostics").GetInt32());
		Assert.IsTrue(answer.GetProperty("truncated").GetBoolean());

		JsonElement files = answer.GetProperty("files");

		Assert.AreEqual(2, files.GetArrayLength());
		Assert.AreEqual(2, files[0].GetProperty("diagnostics").GetArrayLength());
		Assert.IsFalse(files[0].GetProperty("truncated").GetBoolean());
		Assert.AreEqual(1, files[1].GetProperty("diagnostics").GetArrayLength());
		Assert.AreEqual(3, files[1].GetProperty("total").GetInt32());
		Assert.IsTrue(files[1].GetProperty("truncated").GetBoolean());
	}

	[TestMethod]
	public async Task GetWorkspaceDiagnostics_LeavesOutADocumentOutsideTheWorkspaceFolders()
	{
		string outside = Path.Combine(TestPaths.SecondaryRoot, "x.lua");

		DocumentDiagnostics[] all =
		[
			new(DocumentUri: s_closed, IsOpen: false, Version: null, Diagnostics: [Problem(0, 0, 1)]),
			new(DocumentUri: TestDocumentUris.Of(outside), IsOpen: false, Version: null, Diagnostics: [Problem(0, 0, 1)]),
		];

		using var host = new EditorCommandTestHost(
			new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] },
			readWorkspaceDiagnostics: _ => Task.FromResult<IReadOnlyList<DocumentDiagnostics>>(all)
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getWorkspaceDiagnostics"));

		Assert.AreEqual(1, answer.GetProperty("totalFiles").GetInt32());
		Assert.AreEqual(s_closedPath, answer.GetProperty("files")[0].GetProperty("path").GetString());
	}

	[TestMethod]
	public async Task GetWorkspaceDiagnostics_LeavesOutADocumentOfASchemeTheOptionsDoNotList()
	{
		DocumentDiagnostics[] all =
		[
			new(DocumentUri: s_closed, IsOpen: false, Version: null, Diagnostics: [Problem(0, 0, 1)]),
			new(DocumentUri: TestDocumentUris.Of("git:/repo/a.lua"), IsOpen: false, Version: null, Diagnostics: [Problem(0, 0, 1)]),
			new(DocumentUri: TestDocumentUris.NonFile, IsOpen: true, Version: null, Diagnostics: [Problem(0, 0, 1)]),
		];

		using var host = new EditorCommandTestHost(readWorkspaceDiagnostics: _ => Task.FromResult<IReadOnlyList<DocumentDiagnostics>>(all));

		JsonElement answer = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getWorkspaceDiagnostics"));

		Assert.AreEqual(2, answer.GetProperty("totalFiles").GetInt32());

		Assert.IsFalse(
			answer
				.GetProperty("files")
				.EnumerateArray()
				.Any(file => file.GetProperty("path").GetString()!.StartsWith("git:", StringComparison.Ordinal))
		);
	}
}
