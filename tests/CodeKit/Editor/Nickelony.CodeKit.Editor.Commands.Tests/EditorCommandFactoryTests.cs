using System.Text.Json;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the editor commands through a command runner: the context a query reads, the commands that open
/// a document and move the caret, the selection and the scroll position, the bounds they refuse, the workspace folders,
/// and the command that runs an editor command by id.
/// </summary>
[TestClass]
public sealed class EditorCommandFactoryTests
{
	private static readonly string s_firstPath = TestPaths.Script("first.lua");
	private static readonly string s_secondPath = TestPaths.Script("second.lua");

	private static readonly DocumentUri s_first = TestDocumentUris.Of(s_firstPath);
	private static readonly DocumentUri s_second = TestDocumentUris.Of(s_secondPath);

	[TestMethod]
	public void CreateCommands_NullArguments_Throw()
	{
		using var service = new EditorContextService(new FakeUiDispatcher());
		var hooks = new EditorCommandHooks { OpenDocumentAsync = (_, _) => Task.FromResult<CodeEditor?>(null) };

		Assert.ThrowsExactly<ArgumentNullException>(() => EditorCommandFactory.CreateCommands(null!, hooks, new DocumentIdentityPolicy()));
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorCommandFactory.CreateCommands(service, null!, new DocumentIdentityPolicy()));
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorCommandFactory.CreateCommands(service, hooks, null!));
	}

	[TestMethod]
	public void CreateCommands_RootsThatAreRelativeOrDuplicate_Throw()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = ["relative"] }));

		Assert.ThrowsExactly<ArgumentException>(() =>
			new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root, TestPaths.Root] })
		);
	}

	[TestMethod]
	public void CreateCommands_ListsTheEditorCommandsAndTheRunCommandOnlyWhenTheHostGivesOne()
	{
		using var without = new EditorCommandTestHost();
		using var with = new EditorCommandTestHost(withRunCommand: true);

		string[] expected = ["editor.getContext", "editor.goTo", "editor.openDocument", "editor.revealLine", "editor.select"];

		Assert.AreSequenceEqual(expected, [.. without.Descriptors.Select(command => command.Id).Order(StringComparer.Ordinal)]);

		Assert.AreSequenceEqual(
			[.. expected.Append("editor.runCommand").Order(StringComparer.Ordinal)],
			[.. with.Descriptors.Select(command => command.Id).Order(StringComparer.Ordinal)]
		);

		Assert.AreEqual(CommandKind.Query, without.Descriptors.Single(command => command.Id == "editor.getContext").Kind);
		Assert.IsTrue(without.Descriptors.Where(command => command.Id != "editor.getContext").All(command => command.Kind == CommandKind.Action));
		Assert.IsTrue(with.Descriptors.All(command => !string.IsNullOrWhiteSpace(command.Description)));
	}

	[TestMethod]
	public async Task GetContext_ReadsTheActiveDocumentAndTheOpenDocumentsWithDiagnostics()
	{
		var first = new FakeContextDocument(s_first, "alpha\r\nbeta\r\ngamma")
		{
			IsActive = true,
			LanguageId = "lua",
			CaretOffset = 13,
			Selection = new Nickelony.CodeKit.Text.TextRange(3, 10),
			Warnings = [new Nickelony.CodeKit.Text.TextRange(7, 4)],
		};

		var second = new FakeContextDocument(s_second, "other") { IsDirty = true };

		using var host = new EditorCommandTestHost(documents: [first, second], diagnostics: first);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getContext"));
		JsonElement active = value.GetProperty("active");

		Assert.AreEqual(s_firstPath, active.GetProperty("path").GetString());
		Assert.AreEqual("lua", active.GetProperty("languageId").GetString());
		Assert.AreEqual(3, active.GetProperty("lineCount").GetInt32());
		Assert.AreEqual(13, active.GetProperty("caretOffset").GetInt32());
		Assert.AreEqual(2, active.GetProperty("caret").GetProperty("line").GetInt32());
		Assert.AreEqual(3, active.GetProperty("selectionOffset").GetInt32());
		Assert.AreEqual(10, active.GetProperty("selectionLength").GetInt32());
		Assert.AreEqual("ha\r\nbeta\r\n", active.GetProperty("selectedText").GetString());
		Assert.AreEqual(2, active.GetProperty("selection").GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual(0, active.GetProperty("firstVisibleLineIndex").GetInt32());

		JsonElement open = value.GetProperty("openDocuments");

		Assert.AreEqual(2, open.GetArrayLength());
		Assert.IsTrue(open[0].GetProperty("isActive").GetBoolean());
		Assert.IsFalse(open[0].GetProperty("isDirty").GetBoolean());
		Assert.AreEqual(1, open[0].GetProperty("diagnosticCount").GetInt32());
		Assert.AreEqual("warning", open[0].GetProperty("diagnostics")[0].GetProperty("severity").GetString(), ignoreCase: true);
		Assert.AreEqual("W1", open[0].GetProperty("diagnostics")[0].GetProperty("code").GetString());
		Assert.AreEqual(1, open[0].GetProperty("diagnostics")[0].GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(s_secondPath, open[1].GetProperty("path").GetString());
		Assert.IsTrue(open[1].GetProperty("isDirty").GetBoolean());
	}

	[TestMethod]
	public async Task GetContext_WithoutADiagnosticsSource_ReportsNoDiagnosticCountInsteadOfZero()
	{
		using var host = new EditorCommandTestHost(documents: [new FakeContextDocument(s_first, "alpha") { IsActive = true }]);

		JsonElement open = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getContext")).GetProperty("openDocuments");

		Assert.AreEqual(JsonValueKind.Null, open[0].GetProperty("diagnosticCount").ValueKind);
		Assert.AreEqual(0, open[0].GetProperty("diagnostics").GetArrayLength());
	}

	[TestMethod]
	public async Task GetContext_ADocumentOutsideTheWorkspaceFolders_IsLeftOutOfTheActiveDocumentAndTheOpenDocuments()
	{
		DocumentUri outside = TestDocumentUris.Of(Path.Combine(TestPaths.SecondaryRoot, "other.lua"));

		var inside = new FakeContextDocument(s_first, "one");
		var elsewhere = new FakeContextDocument(outside, "two") { IsActive = true };

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] }, documents: [inside, elsewhere]);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getContext"));

		Assert.AreEqual(JsonValueKind.Null, value.GetProperty("active").ValueKind, "the active document lies outside the folders");
		Assert.AreEqual(1, value.GetProperty("openDocuments").GetArrayLength());
		Assert.AreEqual(s_firstPath, value.GetProperty("openDocuments")[0].GetProperty("path").GetString());

		CommandRunResult noPath = await host.RunAsync("editor.goTo {\"line\":0}");

		Assert.AreEqual(CommandRunOutcome.Unavailable, noPath.Outcome);
		Assert.Contains("outside the workspace folders", noPath.Message!);
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task GetContext_WithoutWorkspaceFolders_ShowsEveryDocument()
	{
		DocumentUri elsewhere = TestDocumentUris.Of(Path.Combine(TestPaths.SecondaryRoot, "other.lua"));

		using var host = new EditorCommandTestHost(
			documents: [new FakeContextDocument(s_first, "one"), new FakeContextDocument(elsewhere, "two") { IsActive = true }]
		);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getContext"));

		Assert.AreEqual(2, value.GetProperty("openDocuments").GetArrayLength());
		Assert.AreEqual(Path.Combine(TestPaths.SecondaryRoot, "other.lua"), value.GetProperty("active").GetProperty("path").GetString());
	}

	[TestMethod]
	public async Task GetContext_NamesTheVersionTheHostGivesEachOpenDocument_AndNoneWithoutTheHook()
	{
		var first = new FakeContextDocument(s_first, "one") { IsActive = true };
		var second = new FakeContextDocument(s_second, "two");

		using var versioned = new EditorCommandTestHost(
			documents: [first, second],
			getDocumentVersion: (uri, _) => Task.FromResult<long?>(uri.LocalPath == s_firstPath ? 7 : null)
		);

		using var unversioned = new EditorCommandTestHost(documents: [first, second]);

		JsonElement with = EditorCommandTestHost.ValueOf(await versioned.RunAsync("editor.getContext"));
		JsonElement without = EditorCommandTestHost.ValueOf(await unversioned.RunAsync("editor.getContext"));

		Assert.AreEqual(7, with.GetProperty("active").GetProperty("version").GetInt64());
		Assert.AreEqual(7, with.GetProperty("openDocuments")[0].GetProperty("version").GetInt64());

		Assert.AreEqual(
			JsonValueKind.Null,
			with.GetProperty("openDocuments")[1].GetProperty("version").ValueKind,
			"the host numbers no such document"
		);

		Assert.AreEqual(JsonValueKind.Null, without.GetProperty("active").GetProperty("version").ValueKind);
		Assert.AreEqual(JsonValueKind.Null, without.GetProperty("openDocuments")[0].GetProperty("version").ValueKind);
	}

	[TestMethod]
	public async Task GetContext_WithNoDocuments_HasNoActiveDocument()
	{
		using var host = new EditorCommandTestHost();

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getContext"));

		Assert.AreEqual(JsonValueKind.Null, value.GetProperty("active").ValueKind);
		Assert.AreEqual(0, value.GetProperty("openDocuments").GetArrayLength());
	}

	[TestMethod]
	public async Task OpenDocument_ShowsTheDocumentAndAnswersWithItsCaret()
	{
		using var host = new EditorCommandTestHost();
		FakeCodeEditor editor = host.AddEditor(s_second, 10, 10);

		editor.MoveCaret(2, 4);
		editor.Log.Clear();

		string request = $"editor.openDocument {JsonSerializer.Serialize(new { path = s_secondPath })}";
		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync(request));

		Assert.AreEqual(s_second.ToString(), host.Opened.Single().ToString(), "the document the hook was asked to show");
		Assert.AreEqual(s_secondPath, value.GetProperty("path").GetString());
		Assert.AreEqual(1, value.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(3, value.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
		Assert.IsEmpty(editor.Log);
	}

	[TestMethod]
	public async Task OpenDocument_ADocumentTheHostCannotShow_IsUnavailable()
	{
		using var host = new EditorCommandTestHost();

		CommandRunResult result = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = s_secondPath })}");

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains(s_secondPath, result.Message!);
	}

	[TestMethod]
	public async Task GoTo_MovesTheCaretOfTheNamedDocumentByZeroBasedPosition()
	{
		using var host = new EditorCommandTestHost();
		FakeCodeEditor editor = host.AddEditor(s_second, 5, 8, 3);

		string arguments = JsonSerializer.Serialize(
			new
			{
				line = 1,
				character = 2,
				path = s_secondPath,
			}
		);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync($"editor.goTo {arguments}"));

		Assert.AreSequenceEqual(["move:2:3"], [.. editor.Log]);
		Assert.AreEqual(1, value.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
		Assert.AreEqual(2, value.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task GoTo_WithoutAPath_MovesTheActiveDocument()
	{
		var first = new FakeContextDocument(s_first, "one\r\ntwo") { IsActive = true };

		using var host = new EditorCommandTestHost(documents: [first]);
		FakeCodeEditor editor = host.AddEditor(s_first, 3, 3);

		EditorCommandTestHost.ValueOf(await host.RunAsync("editor.goTo {\"line\":1}"));

		Assert.AreSequenceEqual(["move:2:1"], [.. editor.Log]);
		Assert.AreEqual(s_first.ToString(), host.Opened.Single().ToString());
	}

	[TestMethod]
	public async Task GoTo_WithoutAPathAndNoActiveDocument_IsUnavailable()
	{
		using var host = new EditorCommandTestHost();

		CommandRunResult result = await host.RunAsync("editor.goTo {\"line\":0}");

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("Open a document first", result.Message!);
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	[DataRow(3, 0, "line of the position is 3, but the document has lines 0 to 2")]
	[DataRow(-1, 0, "line of the position is -1")]
	[DataRow(1, 9, "character of the position is 9, but line 1 has characters 0 to 8")]
	[DataRow(1, -1, "character of the position is -1")]
	public async Task GoTo_APositionOutsideTheDocument_IsRefusedWithTheBounds(int line, int character, string expectedMessage)
	{
		using var host = new EditorCommandTestHost();
		FakeCodeEditor editor = host.AddEditor(s_second, 5, 8, 3);

		string arguments = JsonSerializer.Serialize(
			new
			{
				line,
				character,
				path = s_secondPath,
			}
		);

		CommandRunResult result = await host.RunAsync($"editor.goTo {arguments}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.Contains(expectedMessage, result.Message!);
		Assert.IsEmpty(editor.Log);
	}

	[TestMethod]
	public async Task Select_SelectsTheRangeAndAnswersWithIt()
	{
		using var host = new EditorCommandTestHost();
		FakeCodeEditor editor = host.AddEditor(s_second, 5, 8, 3);

		string arguments = JsonSerializer.Serialize(
			new
			{
				startLine = 0,
				startCharacter = 2,
				endLine = 1,
				endCharacter = 4,
				path = s_secondPath,
			}
		);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync($"editor.select {arguments}"));

		Assert.AreSequenceEqual(["select:0:2-1:4"], [.. editor.Log]);
		Assert.AreEqual(4, value.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public async Task Select_ARangeThatEndsBeforeItStartsOrLeavesTheDocument_IsRefused()
	{
		using var host = new EditorCommandTestHost();
		FakeCodeEditor editor = host.AddEditor(s_second, 5, 8, 3);

		string reversed = JsonSerializer.Serialize(
			new
			{
				startLine = 1,
				startCharacter = 4,
				endLine = 0,
				endCharacter = 2,
				path = s_secondPath,
			}
		);

		CommandRunResult reversedResult = await host.RunAsync($"editor.select {reversed}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, reversedResult.Outcome);
		Assert.Contains("ends before it starts", reversedResult.Message!);

		string beyond = JsonSerializer.Serialize(
			new
			{
				startLine = 0,
				startCharacter = 0,
				endLine = 2,
				endCharacter = 4,
				path = s_secondPath,
			}
		);

		CommandRunResult beyondResult = await host.RunAsync($"editor.select {beyond}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, beyondResult.Outcome);
		Assert.Contains("end of the range", beyondResult.Message!);
		Assert.IsEmpty(editor.Log);
	}

	[TestMethod]
	public async Task RevealLine_ScrollsTheLineWithoutMovingTheCaret()
	{
		using var host = new EditorCommandTestHost();
		FakeCodeEditor editor = host.AddEditor(s_second, 5, 8, 3);

		string arguments = JsonSerializer.Serialize(new { line = 2, path = s_secondPath });
		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync($"editor.revealLine {arguments}"));

		Assert.AreSequenceEqual(["reveal:3"], [.. editor.Log]);
		Assert.AreEqual(2, value.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());

		CommandRunResult beyond = await host.RunAsync($"editor.revealLine {JsonSerializer.Serialize(new { line = 3, path = s_secondPath })}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, beyond.Outcome);
		Assert.HasCount(1, editor.Log);
	}

	[TestMethod]
	public async Task APathOutsideTheWorkspaceFolders_IsRefusedBeforeTheHostSeesIt()
	{
		string outside = Path.Combine(TestPaths.SecondaryRoot, "other.lua");

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] });

		host.AddEditor(TestDocumentUris.Of(outside), 5);

		(string Id, string Arguments)[] requests =
		[
			("editor.openDocument", JsonSerializer.Serialize(new { path = outside })),
			("editor.goTo", JsonSerializer.Serialize(new { line = 0, path = outside })),
			("editor.revealLine", JsonSerializer.Serialize(new { line = 0, path = outside })),
		];

		foreach ((string id, string arguments) in requests)
		{
			CommandRunResult result = await host.RunAsync($"{id} {arguments}");

			Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome, id);
			Assert.Contains("outside the workspace folders", result.Message!);
		}

		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public void WorkspaceRootFolderPaths_DefaultToNoFolder_AndNullIsTheExplicitOptInToAnyPath()
	{
		Assert.IsNotNull(EditorCommandOptions.Default.WorkspaceRootFolderPaths);
		Assert.IsEmpty(EditorCommandOptions.Default.WorkspaceRootFolderPaths);
		Assert.IsEmpty(new EditorCommandOptions().WorkspaceRootFolderPaths!);
		Assert.IsNull(new EditorCommandOptions { WorkspaceRootFolderPaths = null }.WorkspaceRootFolderPaths);
	}

	[TestMethod]
	public async Task OmittedOptionsAndTheDefault_ServeNoFile_AndTheExplicitNullServesAny()
	{
		var dispatcher = new FakeUiDispatcher();
		using var service = new EditorContextService(dispatcher);
		var opened = new List<DocumentUri>();

		var hooks = new EditorCommandHooks
		{
			OpenDocumentAsync = (uri, _) =>
			{
				opened.Add(uri);
				return Task.FromResult<CodeEditor?>(null);
			},
		};

		string request = $"editor.openDocument {JsonSerializer.Serialize(new { path = s_firstPath })}";

		foreach (EditorCommandOptions? options in new EditorCommandOptions?[] { null, EditorCommandOptions.Default })
		{
			var runner = new CommandRunner(
				new CommandCatalog(EditorCommandFactory.CreateCommands(service, hooks, new DocumentIdentityPolicy(), options)),
				new CommandRunnerOptions { Dispatcher = dispatcher }
			);

			Assert.IsTrue(CommandRunRequest.TryParse(request, out CommandRunRequest? parsed, out string? error), error);

			CommandRunResult refused = await runner.RunAsync(parsed);

			Assert.AreEqual(CommandRunOutcome.InvalidArguments, refused.Outcome);
			Assert.Contains("lists no workspace folder", refused.Message!);
			Assert.IsEmpty(opened);
		}

		using var anyPath = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = null });

		anyPath.AddEditor(s_first, 5);
		EditorCommandTestHost.ValueOf(await anyPath.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = s_firstPath })}"));

		Assert.AreEqual(s_first, anyPath.Opened.Single());
	}

	[TestMethod]
	public async Task WithNoFolder_ADocumentOfAListedSchemeStillGoesToTheHost()
	{
		using var host = new EditorCommandTestHost(EditorCommandOptions.Default);

		host.AddEditor(TestDocumentUris.NonFile, 5);

		EditorCommandTestHost.ValueOf(
			await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = TestDocumentUris.NonFile.ToString() })}")
		);

		Assert.AreEqual(TestDocumentUris.NonFile, host.Opened.Single());

		CommandRunResult file = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = s_firstPath })}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, file.Outcome);
		Assert.HasCount(1, host.Opened);
	}

	[TestMethod]
	public async Task TheIdentityPolicyOfTheHost_DecidesWhetherAPathSpelledInAnotherCaseLiesInsideAWorkspaceFolder()
	{
		string respelled = Path.Combine(TestPaths.Root.ToUpperInvariant(), "inside.lua");
		string argument = JsonSerializer.Serialize(new { path = respelled });

		var caseSensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };
		var caseInsensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

		using var sensitive = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] }, identityPolicy: caseSensitive);
		using var insensitive = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] }, identityPolicy: caseInsensitive);

		insensitive.AddEditor(TestDocumentUris.Of(respelled), 5);

		CommandRunResult refused = await sensitive.RunAsync($"editor.openDocument {argument}");
		CommandRunResult accepted = await insensitive.RunAsync($"editor.openDocument {argument}");

		// The root spelled in capitals is another folder to a case-sensitive host, unless the platform folds case.
		if (!string.Equals(TestPaths.Root, TestPaths.Root.ToUpperInvariant(), StringComparison.Ordinal))
			Assert.AreEqual(CommandRunOutcome.InvalidArguments, refused.Outcome);

		Assert.AreEqual(CommandRunOutcome.Completed, accepted.Outcome);
	}

	[TestMethod]
	public async Task APathInsideTheWorkspaceFolders_IsAcceptedAndARelativePathStartsAtTheFirstFolder()
	{
		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root, TestPaths.SecondaryRoot] });

		host.AddEditor(s_first, 5);

		EditorCommandTestHost.ValueOf(await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = s_firstPath })}"));

		EditorCommandTestHost.ValueOf(
			await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = Path.Combine("Scripts", "first.lua") })}")
		);

		Assert.HasCount(2, host.Opened);
		Assert.AreEqual(s_first.ToString(), host.Opened[0].ToString());
		Assert.AreEqual(s_firstPath, host.Opened[1].LocalPath);
	}

	[TestMethod]
	public async Task ASiblingFolderThatSharesANamePrefixWithARoot_IsOutside()
	{
		string sibling = Path.Combine(TestPaths.Root + "Backup", "first.lua");

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] });

		CommandRunResult result = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = sibling })}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
	}

	[TestMethod]
	public async Task ARelativePathWithoutWorkspaceFolders_IsRefused()
	{
		using var host = new EditorCommandTestHost();

		CommandRunResult result = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = "first.lua" })}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.Contains("full path", result.Message!);
	}

	[TestMethod]
	public async Task ADocumentThatIsNoFile_GoesToTheHostWithoutAFolderTest()
	{
		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] });
		FakeCodeEditor editor = host.AddEditor(TestDocumentUris.NonFile, 4);

		string arguments = JsonSerializer.Serialize(
			new
			{
				line = 0,
				character = 1,
				path = TestDocumentUris.NonFile.ToString(),
			}
		);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync($"editor.goTo {arguments}"));

		Assert.AreSequenceEqual(["move:1:2"], [.. editor.Log]);
		Assert.AreEqual(TestDocumentUris.NonFile.ToString(), value.GetProperty("path").GetString());
	}

	[TestMethod]
	[DataRow("c:../../../../../../../../../../Windows/win.ini")]
	[DataRow("c:foo.lua")]
	[DataRow("Z:..")]
	public async Task ADriveRelativePath_IsALocalPathAndNeverReachesTheHostAsAUri(string path)
	{
		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] });

		CommandRunResult result = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path })}");

		foreach (DocumentUri opened in host.Opened)
		{
			Assert.IsTrue(opened.IsFile, $"{opened} reached the hook as a {opened.Scheme} URI");

			Assert.IsTrue(
				opened.LocalPath.StartsWith(TestPaths.Root, StringComparison.OrdinalIgnoreCase),
				$"{opened} lies outside the workspace folders"
			);
		}

		if (OperatingSystem.IsWindows())
		{
			Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome, result.Message);
			Assert.Contains("outside the workspace folders", result.Message!);
			Assert.IsEmpty(host.Opened);
		}
	}

	[TestMethod]
	[DataRow("https://example.com/a.lua")]
	[DataRow("git:/repo/a.lua")]
	[DataRow("untitled-x:name")]
	public async Task AUriOfASchemeTheOptionsDoNotList_IsRefusedBeforeTheHostSeesIt(string path)
	{
		using var host = new EditorCommandTestHost();

		CommandRunResult result = await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path })}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);

		Assert.Contains("is not served", result.Message!);
		Assert.Contains("file, untitled", result.Message!);

		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task AUriOfAListedScheme_GoesToTheHost()
	{
		using var host = new EditorCommandTestHost(new EditorCommandOptions { AdditionalDocumentSchemes = ["Git"] });

		host.AddEditor(TestDocumentUris.Of("git:/repo/a.lua"), 5);

		EditorCommandTestHost.ValueOf(await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path = "git:/repo/a.lua" })}"));

		Assert.AreEqual("git", host.Opened.Single().Scheme);

		CommandRunResult untitled = await host.RunAsync(
			$"editor.openDocument {JsonSerializer.Serialize(new { path = TestDocumentUris.NonFile.ToString() })}"
		);

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, untitled.Outcome, "a host that lists only git serves no untitled document");
	}

	[TestMethod]
	[DataRow("")]
	[DataRow(" ")]
	[DataRow("c", DisplayName = "A one-letter scheme is the drive of a Windows path")]
	[DataRow("1scheme")]
	[DataRow("a:b")]
	public void AdditionalDocumentSchemes_AnEntryThatIsNoScheme_Throws(string entry)
	{
		Assert.ThrowsExactly<ArgumentException>(() => new EditorCommandOptions { AdditionalDocumentSchemes = ["git", entry] });
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorCommandOptions { AdditionalDocumentSchemes = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorCommandOptions { AdditionalDocumentSchemes = [null!] });
	}

	[TestMethod]
	public void AdditionalDocumentSchemes_AreLowercasedAndDeduplicated_AndDefaultToUntitled()
	{
		Assert.AreSequenceEqual(["untitled"], [.. EditorCommandOptions.Default.AdditionalDocumentSchemes]);
		Assert.AreSequenceEqual(["git", "jar"], [.. new EditorCommandOptions { AdditionalDocumentSchemes = ["GIT", "git", "Jar"] }.AdditionalDocumentSchemes]);
		Assert.IsEmpty(new EditorCommandOptions { AdditionalDocumentSchemes = [] }.AdditionalDocumentSchemes);
	}

	[TestMethod]
	public async Task RunCommand_RunsTheIdThroughTheHostAndRefusesAnUnknownOne()
	{
		using var host = new EditorCommandTestHost(withRunCommand: true);

		JsonElement ran = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.runCommand {\"id\":\"format\"}"));

		Assert.AreEqual("format", ran.GetProperty("id").GetString());
		Assert.AreSequenceEqual(["format"], [.. host.RunEditorCommands]);

		CommandRunResult unknown = await host.RunAsync("editor.runCommand {\"id\":\"unknown\"}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, unknown.Outcome);
		Assert.Contains("The editor command 'unknown' does not exist or may not be run", unknown.Message!);

		CommandRunResult blank = await host.RunAsync("editor.runCommand {\"id\":\" \"}");

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, blank.Outcome);
		Assert.HasCount(2, host.RunEditorCommands);
	}
}
