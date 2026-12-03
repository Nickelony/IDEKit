using Microsoft.Extensions.Logging;
using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers <see cref="WorkspaceEditParser"/> precedence and fail-closed rules.</summary>
[TestClass]
public sealed class WorkspaceEditParserTests
{
	[TestMethod]
	public void Parse_NullResponse_ReturnsNull() => Assert.IsNull(WorkspaceEditParser.Parse(null, TestPaths.IdentityPolicy));

	[TestMethod]
	public void Parse_ResponseWithoutChangesOrDocumentChanges_ReturnsNull()
	{
		var response = new WorkspaceEditPayload(changes: null, documentChanges: null);
		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy));
	}

	[TestMethod]
	public void Parse_WithLocalOnly_FailsClosedForATargetOnAnotherMachine()
	{
		(string localUri, _) = CreateTarget("local.lua");
		TextEditPayload edit = CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x");

		var byChanges = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?> { [localUri] = [edit], ["file://server/share/remote.lua"] = [edit] },
			documentChanges: null
		);

		var byDocumentChanges = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [CreateDocumentChange(localUri, edit), CreateDocumentChange("file://server/share/remote.lua", edit)]
		);

		Assert.IsNull(WorkspaceEditParser.Parse(byChanges, TestPaths.IdentityPolicy, authority: FileUriAuthorityPolicy.LocalOnly));
		Assert.IsNull(WorkspaceEditParser.Parse(byDocumentChanges, TestPaths.IdentityPolicy, authority: FileUriAuthorityPolicy.LocalOnly));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("file:///c:/a.lua:stream")]
	[DataRow("file:///c:/NUL")]
	public void Parse_OnWindows_FailsClosedForATargetOnAStreamOrADeviceInsteadOfThrowing(string uri)
	{
		(string localUri, _) = CreateTarget("local.lua");
		TextEditPayload edit = CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x");

		var byChanges = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?> { [localUri] = [edit], [uri] = [edit] },
			documentChanges: null
		);

		var byDocumentChanges = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [CreateDocumentChange(localUri, edit), CreateDocumentChange(uri, edit)]
		);

		Assert.IsNull(WorkspaceEditParser.Parse(byChanges, TestPaths.IdentityPolicy));
		Assert.IsNull(WorkspaceEditParser.Parse(byDocumentChanges, TestPaths.IdentityPolicy));
	}

	[TestMethod]
	public void Parse_PrefersDocumentChangesOverChanges()
	{
		(string uri, string filePath) = CreateTarget("precedence.lua");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[uri] = [CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "from-changes")],
			},

			documentChanges:
			[
				CreateDocumentChange(uri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "from-document-changes")),
			]
		);

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy);

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(filePath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual("from-document-changes", workspaceEdit.DocumentEdits[0].TextEdits[0].NewText);
	}

	[TestMethod]
	public void Parse_EmptyDocumentChangesList_FallsBackToPopulatedChanges()
	{
		(string uri, string filePath) = CreateTarget("fallback-empty.lua");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[uri] = [CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "from-changes")],
			},

			documentChanges: []
		);

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy);

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(filePath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual("from-changes", workspaceEdit.DocumentEdits[0].TextEdits[0].NewText);
	}

	[TestMethod]
	public void Parse_DocumentChangesWithOnlySkippedEdits_FallsBackToPopulatedChanges()
	{
		(string uri, string filePath) = CreateTarget("fallback-skipped.lua");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[uri] = [CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "from-changes")],
			},

			documentChanges:
			[
				CreateDocumentChange(uri, CreateEdit(startLine: -1, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "malformed-range")),
			]
		);

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy);

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(filePath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual("from-changes", workspaceEdit.DocumentEdits[0].TextEdits[0].NewText);
	}

	[TestMethod]
	public void Parse_DocumentChangeWithNullEditList_FallsBackToPopulatedChanges()
	{
		(string changesUri, string changesPath) = CreateTarget("fallback-changes.lua");
		(string documentUri, _) = CreateTarget("fallback-null-edits.lua");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[changesUri] = [CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 5, newText: "renamed")],
			},

			documentChanges:
			[
				new WorkspaceDocumentChangePayload(
					textDocument: new OptionalVersionedTextDocumentIdentifier(documentUri, Version: null),
					edits: null,
					kind: null,
					uri: null,
					oldUri: null,
					newUri: null
				),
			]
		);

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy);

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(changesPath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.AreEqual("renamed", workspaceEdit.DocumentEdits[0].TextEdits[0].NewText);
	}

	[TestMethod]
	public void Parse_UnresolvableDocumentChangeUri_FailsClosed()
	{
		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateDocumentChange(
					"https://example.com/remote.lua",
					CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "remote")
				),
			]
		);

		using var logger = new RecordingLogger(LogLevel.Warning);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, logger));
		Assert.HasCount(1, logger.Logs);
		Assert.Contains("could not be resolved to a file or a tracked document", logger.Logs[0]);
	}

	[TestMethod]
	public void Parse_UnresolvableChangeMapUri_FailsClosed()
	{
		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				["untitled:Untitled-1"] = [CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "untitled")],
			},

			documentChanges: null
		);

		using var logger = new RecordingLogger(LogLevel.Warning);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, logger));
		Assert.HasCount(1, logger.Logs);
		Assert.Contains("change-map URI could not be resolved", logger.Logs[0]);
	}

	[TestMethod]
	public void Parse_ATargetThatIsNoFileAndNotTracked_FailsClosed()
	{
		(string localUri, _) = CreateTarget("local.lua");
		TextEditPayload edit = CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x");

		var byChanges = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?> { [localUri] = [edit], ["untitled:Untitled-1"] = [edit] },
			documentChanges: null
		);

		var byDocumentChanges = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [CreateDocumentChange(localUri, edit), CreateDocumentChange("untitled:Untitled-1", edit)]
		);

		Assert.IsNull(WorkspaceEditParser.Parse(byChanges, TestPaths.IdentityPolicy));
		Assert.IsNull(WorkspaceEditParser.Parse(byDocumentChanges, TestPaths.IdentityPolicy));
		Assert.IsNull(WorkspaceEditParser.Parse(byChanges, TestPaths.IdentityPolicy, isTracked: static _ => false));
		Assert.IsNull(WorkspaceEditParser.Parse(byDocumentChanges, TestPaths.IdentityPolicy, isTracked: static _ => false));
	}

	[TestMethod]
	public void Parse_ATargetThatIsNoFileAndTracked_IsAnEditOfThatDocument()
	{
		(string localUri, string localPath) = CreateTarget("local.lua");
		TextEditPayload edit = CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x");

		var byChanges = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?> { [localUri] = [edit], ["untitled:Untitled-1"] = [edit] },
			documentChanges: null
		);

		var byDocumentChanges = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [CreateDocumentChange(localUri, edit), CreateDocumentChange("untitled:Untitled-1", edit)]
		);

		Func<DocumentUri, bool> isTracked = static documentUri => documentUri.ToString() == "untitled:Untitled-1";

		foreach (WorkspaceEditPayload response in new[] { byChanges, byDocumentChanges })
		{
			WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, isTracked: isTracked);

			Assert.IsNotNull(workspaceEdit);
			Assert.HasCount(2, workspaceEdit.DocumentEdits);
			Assert.AreEqual(localPath, workspaceEdit.DocumentEdits[0].DocumentUri.LocalPath);
			Assert.AreEqual("untitled:Untitled-1", workspaceEdit.DocumentEdits[1].DocumentUri.ToString());
			Assert.IsNull(workspaceEdit.DocumentEdits[1].DocumentUri.LocalPath);
		}
	}

	[TestMethod]
	public void Parse_AFileTargetOnAnotherMachine_StaysRejectedWhateverIsTracked()
	{
		TextEditPayload edit = CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?> { ["file://server/share/remote.lua"] = [edit] },
			documentChanges: null
		);

		Assert.IsNull(
			WorkspaceEditParser.Parse(
				response,
				identityPolicy: TestPaths.IdentityPolicy,
				authority: FileUriAuthorityPolicy.LocalOnly,
				isTracked: static _ => true
			)
		);
	}

	[TestMethod]
	public void Parse_ChangeMapEntryWithNullEditList_IsTreatedAsAbsent()
	{
		(string uri, _) = CreateTarget("null-entry.lua");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?> { [uri] = null },
			documentChanges: null
		);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy));
	}

	[TestMethod]
	[DataRow(false, 2)]
	[DataRow(true, 1)]
	public void Parse_ChangeMapKeysThatDifferOnlyByCase_FollowThePathComparison(bool ignoreCase, int expectedDocumentCount)
	{
		string firstPath = Path.Combine(Path.GetTempPath(), "Scripts", "case.lua");
		string secondPath = Path.Combine(Path.GetTempPath(), "Scripts", "CASE.lua");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[FileUriConversion.FromPath(firstPath)] =
				[
					CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, newText: "first"),
				],

				[FileUriConversion.FromPath(secondPath)] =
				[
					CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, newText: "second"),
				],
			},

			documentChanges: null
		);

		LocalPathComparisonPolicy pathComparison = ignoreCase ? LocalPathComparisonPolicy.CaseInsensitive : LocalPathComparisonPolicy.CaseSensitive;

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, new DocumentIdentityPolicy { DefaultPathComparison = pathComparison });

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(expectedDocumentCount, workspaceEdit.DocumentEdits);
	}

	[TestMethod]
	[DataRow("create")]
	[DataRow("rename")]
	[DataRow("delete")]
	public void Parse_UnsupportedResourceOperation_FailsClosed(string kind)
	{
		(string uri, _) = CreateTarget("resource.lua");

		var response = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [new WorkspaceDocumentChangePayload(textDocument: null, edits: null, kind, uri, oldUri: null, newUri: null)]
		);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy));
	}

	[TestMethod]
	public void Parse_ResourceOperationAfterValidEdit_FailsTheWholeEdit()
	{
		(string firstUri, _) = CreateTarget("first.lua");
		(string secondUri, _) = CreateTarget("second.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateDocumentChange(firstUri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 5, newText: "local")),
				new WorkspaceDocumentChangePayload(textDocument: null, edits: null, kind: "rename", uri: null, oldUri: firstUri, newUri: secondUri),
			]
		);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy));
	}

	private static WorkspaceDocumentChangePayload CreateOperation(
		string kind,
		string? uri = null,
		string? oldUri = null,
		string? newUri = null,
		WorkspaceResourceOperationOptionsPayload? options = null
	)
	{
		return new(textDocument: null, edits: null, kind, uri, oldUri, newUri, options);
	}

	private static WorkspaceEdit? ParseAllowingOperations(WorkspaceEditPayload response, ILogger? logger = null) =>
		WorkspaceEditParser.Parse(response, identityPolicy: TestPaths.IdentityPolicy, logger, allowsResourceOperations: true);

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_KeepsTheStepsInTheOrderOfTheServer()
	{
		(string newUri, _) = CreateTarget("created.lua");
		(string oldUri, _) = CreateTarget("old.lua");
		(string movedUri, _) = CreateTarget("moved.lua");
		(string doomedUri, _) = CreateTarget("doomed.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateOperation("create", uri: newUri),
				CreateDocumentChange(newUri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "return 1")),
				CreateOperation("rename", oldUri: oldUri, newUri: movedUri),
				CreateDocumentChange(movedUri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "-- moved")),
				CreateOperation("delete", uri: doomedUri),
			]
		);

		WorkspaceEdit? edit = ParseAllowingOperations(response);

		Assert.IsNotNull(edit);
		Assert.HasCount(5, edit.Changes);
		Assert.IsInstanceOfType<CreateFile>(edit.Changes[0]);
		Assert.AreEqual(newUri, ((TextDocumentEdit)edit.Changes[1]).DocumentUri.ToString(), ignoreCase: true);
		Assert.IsInstanceOfType<RenameFile>(edit.Changes[2]);
		Assert.AreEqual(movedUri, ((TextDocumentEdit)edit.Changes[3]).DocumentUri.ToString(), ignoreCase: true);
		Assert.IsInstanceOfType<DeleteFile>(edit.Changes[4]);
		Assert.AreEqual(2, edit.DocumentEdits.Count);
		Assert.IsTrue(edit.HasResourceOperations);
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_ReadsTheOptionsOfEachOperation()
	{
		(string firstUri, _) = CreateTarget("first.lua");
		(string secondUri, _) = CreateTarget("second.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateOperation(
					"create",
					uri: firstUri,
					options: new WorkspaceResourceOperationOptionsPayload(Overwrite: true, IgnoreIfExists: true)
				),

				CreateOperation(
					kind: "rename",
					oldUri: firstUri,
					newUri: secondUri,
					options: new WorkspaceResourceOperationOptionsPayload(IgnoreIfExists: true)
				),

				CreateOperation(
					"delete",
					uri: secondUri,
					options: new WorkspaceResourceOperationOptionsPayload(Recursive: true, IgnoreIfNotExists: true)
				),

				CreateOperation("delete", uri: firstUri),
			]
		);

		WorkspaceEdit edit = ParseAllowingOperations(response)!;

		var create = (CreateFile)edit.Changes[0];
		var rename = (RenameFile)edit.Changes[1];
		var delete = (DeleteFile)edit.Changes[2];
		var plainDelete = (DeleteFile)edit.Changes[3];

		Assert.IsTrue(create.Overwrite && create.IgnoreIfExists);
		Assert.IsTrue(rename.IgnoreIfExists);
		Assert.IsFalse(rename.Overwrite);
		Assert.IsTrue(delete.Recursive && delete.IgnoreIfNotExists);
		Assert.IsFalse(plainDelete.Recursive || plainDelete.IgnoreIfNotExists);
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_KeepsTwoTextEntriesOfOneDocumentApartAroundAnOperation()
	{
		(string uri, _) = CreateTarget("around.lua");
		(string movedUri, _) = CreateTarget("around-moved.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateDocumentChange(uri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "a")),
				CreateOperation("rename", oldUri: uri, newUri: movedUri),
				CreateDocumentChange(uri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "b")),
			]
		);

		WorkspaceEdit edit = ParseAllowingOperations(response)!;

		Assert.HasCount(3, edit.Changes);
		Assert.AreEqual("a", ((TextDocumentEdit)edit.Changes[0]).TextEdits[0].NewText);
		Assert.AreEqual("b", ((TextDocumentEdit)edit.Changes[2]).TextEdits[0].NewText);
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_MapsTheVersionOfEachTextEntry()
	{
		(string uri, _) = CreateTarget("versioned.lua");
		(string createdUri, _) = CreateTarget("versioned-new.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateOperation("create", uri: createdUri),

				CreateVersionedDocumentChange(
					uri,
					version: 3,
					CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "a")
				),
			]
		);

		WorkspaceEdit edit = WorkspaceEditParser.Parse(
			response,
			identityPolicy: TestPaths.IdentityPolicy,
			hostVersionOf: (_, serverVersion) => serverVersion * 10L,
			allowsResourceOperations: true
		)!;

		Assert.AreEqual(30L, ((TextDocumentEdit)edit.Changes[1]).Version);
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_DropsATextEntryWithoutConvertibleEdits()
	{
		(string uri, _) = CreateTarget("empty.lua");
		(string createdUri, _) = CreateTarget("empty-new.lua");

		var response = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [CreateDocumentChange(uri), CreateOperation("create", uri: createdUri)]
		);

		WorkspaceEdit edit = ParseAllowingOperations(response)!;

		Assert.IsInstanceOfType<CreateFile>(Assert.ContainsSingle(edit.Changes));
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_FailsClosedForATargetThatIsNoFile()
	{
		(string fileUri, _) = CreateTarget("file.lua");

		foreach (
			WorkspaceDocumentChangePayload operation in new[]
			{
				CreateOperation("create", uri: "untitled:Untitled-1"),
				CreateOperation("delete", uri: "untitled:Untitled-1"),
				CreateOperation("rename", oldUri: fileUri, newUri: "untitled:Untitled-1"),
				CreateOperation("rename", oldUri: "untitled:Untitled-1", newUri: fileUri),
				CreateOperation("create", uri: "file://server/share/remote.lua"),
			}
		)
		{
			var response = new WorkspaceEditPayload(changes: null, documentChanges: [operation]);
			Assert.IsNull(ParseAllowingOperations(response, logger: null), $"{operation.Kind} {operation.Uri} {operation.OldUri} {operation.NewUri}");
		}
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_FailsClosedForAnOperationWithoutItsMembers()
	{
		var response = new WorkspaceEditPayload(
			changes: null,
			documentChanges: [CreateOperation("rename", oldUri: CreateTarget("only-old.lua").Uri)]
		);

		Assert.IsNull(ParseAllowingOperations(response));
	}

	[TestMethod]
	[DataRow("create")]
	[DataRow("delete")]
	public void Parse_AHostThatAppliesResourceOperations_FailsClosedForACreateOrDeleteWithoutATarget(string kind)
	{
		var response = new WorkspaceEditPayload(changes: null, documentChanges: [CreateOperation(kind)]);
		Assert.IsNull(ParseAllowingOperations(response));
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_FailsClosedForAnEntryOfAnUnknownKind()
	{
		var response = new WorkspaceEditPayload(changes: null, documentChanges: [CreateOperation("copy", uri: CreateTarget("target.lua").Uri)]);
		Assert.IsNull(ParseAllowingOperations(response));
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_FailsClosedForATextEntryOnAnUnresolvableUri()
	{
		(string createdUri, _) = CreateTarget("created-before.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateOperation("create", uri: createdUri),

				CreateDocumentChange(
					"file://server/share/remote.lua",
					CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x")
				),
			]
		);

		Assert.IsNull(ParseAllowingOperations(response));
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_StillFailsClosedForATextEntryOnAnUntrackedDocumentThatIsNoFile()
	{
		(string createdUri, _) = CreateTarget("created-with-untitled.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateOperation("create", uri: createdUri),
				CreateDocumentChange("untitled:Untitled-1", CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x")),
			]
		);

		Assert.IsNull(ParseAllowingOperations(response));

		Assert.IsNotNull(
			WorkspaceEditParser.Parse(
				response,
				identityPolicy: TestPaths.IdentityPolicy,
				isTracked: uri => uri.ToString() == "untitled:Untitled-1",
				allowsResourceOperations: true
			)
		);
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_KeepsTheTextOnlyBehaviorForAListWithoutOperations()
	{
		(string uri, _) = CreateTarget("text-only.lua");
		TextEditPayload edit = CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x");

		var response = new WorkspaceEditPayload(changes: null, documentChanges: [CreateDocumentChange(uri, edit), CreateDocumentChange(uri, edit)]);

		WorkspaceEdit parsed = ParseAllowingOperations(response)!;

		Assert.IsFalse(parsed.HasResourceOperations);
		Assert.HasCount(1, parsed.DocumentEdits);
		Assert.HasCount(2, parsed.DocumentEdits[0].TextEdits);
	}

	[TestMethod]
	public void Parse_AHostThatAppliesResourceOperations_LogsAWarningForAnOperationItCannotCarryOut()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		var response = new WorkspaceEditPayload(changes: null, documentChanges: [CreateOperation("create", uri: "untitled:Untitled-1")]);

		Assert.IsNull(ParseAllowingOperations(response, logger));
		Assert.Contains("not a local file", Assert.ContainsSingle(logger.Logs));
	}

	[TestMethod]
	public void Parse_UnsupportedResourceOperation_LogsAWarningThatNamesBothUris()
	{
		(string firstUri, _) = CreateTarget("first.lua");
		(string secondUri, _) = CreateTarget("second.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				new WorkspaceDocumentChangePayload(textDocument: null, edits: null, kind: "rename", uri: null, oldUri: firstUri, newUri: secondUri),
			]
		);

		using var logger = new RecordingLogger(LogLevel.Warning);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, logger));
		Assert.HasCount(1, logger.Logs);
		Assert.Contains("unsupported resource operation", logger.Logs[0]);
		Assert.Contains("workspace edit", logger.Logs[0]);
		Assert.Contains("first.lua", logger.Logs[0]);
		Assert.Contains("second.lua", logger.Logs[0]);
	}

	[TestMethod]
	public void Parse_UnsupportedResourceOperation_CutsTheServerTextItLogsAtTheBound()
	{
		string longUri = "file:///server/" + new string('u', 300);

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				new WorkspaceDocumentChangePayload(textDocument: null, edits: null, kind: "rename", uri: null, oldUri: longUri, newUri: longUri),
			]
		);

		using var logger = new RecordingLogger(LogLevel.Warning);

		Assert.IsNull(WorkspaceEditParser.Parse(response, identityPolicy: TestPaths.IdentityPolicy, logger, maxLoggedTextCharacters: 20));
		Assert.HasCount(1, logger.Logs);
		Assert.Contains(" [cut: 315 characters]", logger.Logs[0]);
		Assert.DoesNotContain(new string('u', 100), logger.Logs[0]);
	}

	[TestMethod]
	public void Parse_UnresolvableChangeMapUri_CutsTheServerTextItLogsAtTheBound()
	{
		string longUri = "untitled:" + new string('u', 300);

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[longUri] = [CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x")],
			},

			documentChanges: null
		);

		using var logger = new RecordingLogger(LogLevel.Warning);

		Assert.IsNull(WorkspaceEditParser.Parse(response, identityPolicy: TestPaths.IdentityPolicy, logger, maxLoggedTextCharacters: 20));
		Assert.HasCount(1, logger.Logs);
		Assert.Contains(" [cut: 309 characters]", logger.Logs[0]);
		Assert.DoesNotContain(new string('u', 100), logger.Logs[0]);

		using var unboundedLogger = new RecordingLogger(LogLevel.Warning);

		Assert.IsNull(
			WorkspaceEditParser.Parse(response, identityPolicy: TestPaths.IdentityPolicy, logger: unboundedLogger, maxLoggedTextCharacters: null)
		);

		Assert.Contains(longUri, Assert.ContainsSingle(unboundedLogger.Logs));
	}

	[TestMethod]
	public void Parse_SkipsMalformedEditsButKeepsValidOnes()
	{
		(string uri, string filePath) = CreateTarget("mixed-edits.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateDocumentChange(
					uri,
					new TextEditPayload(Range: null, NewText: "missing-range"),
					new TextEditPayload(Range: CreateRange(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0), NewText: null),
					CreateEdit(startLine: 1, startCharacter: 0, endLine: 1, endCharacter: 4, newText: "kept")
				),
			]
		);

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy);

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(filePath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.HasCount(1, workspaceEdit.DocumentEdits[0].TextEdits);

		TextEdit textEdit = workspaceEdit.DocumentEdits[0].TextEdits[0];

		Assert.AreEqual("kept", textEdit.NewText);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 4)), textEdit.Range);
	}

	[TestMethod]
	public void Parse_AllMalformedEdits_ReturnsNull()
	{
		(string uri, _) = CreateTarget("all-malformed.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateDocumentChange(
					uri,
					new TextEditPayload(Range: null, NewText: "missing-range"),
					new TextEditPayload(Range: CreateRange(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0), NewText: null)
				),
			]
		);

		Assert.IsNull(WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy));
	}

	[TestMethod]
	public void Parse_RepeatedDocumentChangesForOneFile_GroupIntoOneDocumentEdit()
	{
		(string uri, string filePath) = CreateTarget("grouped.lua");

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateDocumentChange(uri, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "first")),
				CreateDocumentChange(uri, CreateEdit(startLine: 1, startCharacter: 0, endLine: 1, endCharacter: 0, newText: "second")),
			]
		);

		WorkspaceEdit? workspaceEdit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy);

		Assert.IsNotNull(workspaceEdit);
		Assert.HasCount(1, workspaceEdit.DocumentEdits);
		Assert.AreEqual(TestDocumentUris.Of(filePath).ToString(), workspaceEdit.DocumentEdits[0].DocumentUri.ToString());
		Assert.HasCount(2, workspaceEdit.DocumentEdits[0].TextEdits);
	}

	[TestMethod]
	public void Parse_AVersionTheServerStates_BecomesTheHostsVersionOfThatText()
	{
		(string uri, string filePath) = CreateTarget("versioned.lua");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: 40);
		tracker.Synchronize(filePath, "local a = 2", hostVersion: 41);

		// The server computed the edit for the first text, and the host's text moved on while it worked.
		WorkspaceEdit? earlier = WorkspaceEditParser.Parse(
			Versioned(uri, serverVersion: 1),
			TestPaths.IdentityPolicy,
			hostVersionOf: tracker.GetHostVersion
		);

		WorkspaceEdit? latest = WorkspaceEditParser.Parse(
			Versioned(uri, serverVersion: 2),
			TestPaths.IdentityPolicy,
			hostVersionOf: tracker.GetHostVersion
		);

		Assert.AreEqual(40L, Assert.ContainsSingle(earlier?.DocumentEdits ?? []).Version);
		Assert.AreEqual(41L, Assert.ContainsSingle(latest?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_AVersionTheServerStatesNone_StatesNoVersion()
	{
		(string uri, string filePath) = CreateTarget("versioned-none.lua");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: 40);

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(
			Versioned(uri, serverVersion: null),
			TestPaths.IdentityPolicy,
			hostVersionOf: tracker.GetHostVersion
		);

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_AVersionOfATextThatARequestSynchronizedInANumberedDocument_StatesAVersionNoTextHolds()
	{
		(string uri, string filePath) = CreateTarget("versioned-request-text.lua");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: 40);

		// A request carries the text of the editor, which the host has not published or numbered yet.
		tracker.Synchronize(filePath, "local a = 2");

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(Versioned(uri, serverVersion: 2), TestPaths.IdentityPolicy, hostVersionOf: tracker.GetHostVersion);

		Assert.AreEqual(long.MinValue, Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_AVersionOlderThanTheTrackerRemembers_StatesAVersionNoTextHolds()
	{
		(string uri, string filePath) = CreateTarget("versioned-forgotten.lua");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "local a = 0", leases: DocumentLeaseKinds.Open, hostVersion: 100);

		for (int version = 1; version <= 200; version++)
			tracker.Synchronize(filePath, $"local a = {version}", hostVersion: 100 + version);

		WorkspaceEdit? forgotten = WorkspaceEditParser.Parse(
			Versioned(uri, serverVersion: 1),
			TestPaths.IdentityPolicy,
			hostVersionOf: tracker.GetHostVersion
		);

		WorkspaceEdit? recent = WorkspaceEditParser.Parse(
			Versioned(uri, serverVersion: 200),
			TestPaths.IdentityPolicy,
			hostVersionOf: tracker.GetHostVersion
		);

		Assert.AreEqual(long.MinValue, Assert.ContainsSingle(forgotten?.DocumentEdits ?? []).Version);
		Assert.AreEqual(299L, Assert.ContainsSingle(recent?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_AVersionOfATextTheHostStatedNoVersionFor_StatesNoVersion()
	{
		(string uri, string filePath) = CreateTarget("versioned-unnumbered.lua");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "local a = 1", leases: DocumentLeaseKinds.Open);

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(Versioned(uri, serverVersion: 1), TestPaths.IdentityPolicy, hostVersionOf: tracker.GetHostVersion);

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_ADocumentTheTrackerDoesNotHold_StatesNoVersion()
	{
		(string uri, _) = CreateTarget("versioned-untracked.lua");

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(
			Versioned(uri, serverVersion: 1),
			TestPaths.IdentityPolicy,
			hostVersionOf: new MirroredDocumentTracker().GetHostVersion
		);

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_WithoutATracker_StatesNoVersion()
	{
		(string uri, _) = CreateTarget("versioned-no-tracker.lua");

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(Versioned(uri, serverVersion: 1), TestPaths.IdentityPolicy);

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_TheChangesMapOfAnEdit_StatesNoVersion()
	{
		(string uri, string filePath) = CreateTarget("versioned-changes.lua");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: 40);

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[uri] = [CreateEdit(startLine: 0, startCharacter: 6, endLine: 0, endCharacter: 7, newText: "b")],
			},

			documentChanges: null
		);

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, hostVersionOf: tracker.GetHostVersion);

		Assert.IsNull(Assert.ContainsSingle(edit?.DocumentEdits ?? []).Version);
	}

	[TestMethod]
	public void Parse_EntriesOfOneDocumentThatStateDifferentVersions_KeepTheLowestHostVersion()
	{
		(string uri, string filePath) = CreateTarget("versioned-mixed.lua");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "local a = 1", leases: DocumentLeaseKinds.Open, hostVersion: 40);
		tracker.Synchronize(filePath, "local a = 2", hostVersion: 41);

		var response = new WorkspaceEditPayload(
			changes: null,

			documentChanges:
			[
				CreateVersionedDocumentChange(uri, 2, CreateEdit(startLine: 0, startCharacter: 6, endLine: 0, endCharacter: 7, newText: "b")),
				CreateVersionedDocumentChange(uri, 1, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "-- ")),
				CreateVersionedDocumentChange(uri, null, CreateEdit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "--")),
			]
		);

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, hostVersionOf: tracker.GetHostVersion);

		TextDocumentEdit documentEdit = Assert.ContainsSingle(edit?.DocumentEdits ?? []);

		Assert.HasCount(3, documentEdit.TextEdits);
		Assert.AreEqual(40L, documentEdit.Version);
	}

	private static WorkspaceEditPayload Versioned(string uri, int? serverVersion)
	{
		return new(
			changes: null,

			documentChanges:
			[
				CreateVersionedDocumentChange(
					uri,
					serverVersion,
					CreateEdit(startLine: 0, startCharacter: 6, endLine: 0, endCharacter: 7, newText: "b")
				),
			]
		);
	}

	private static WorkspaceDocumentChangePayload CreateVersionedDocumentChange(string uri, int? version, params TextEditPayload[] edits) =>
		new(textDocument: new OptionalVersionedTextDocumentIdentifier(uri, version), edits, kind: null, uri: null, oldUri: null, newUri: null);

	private static (string Uri, string FilePath) CreateTarget(string fileName)
	{
		string filePath = Path.Combine(Path.GetTempPath(), fileName);
		string uri = FileUriConversion.FromPath(filePath);

		FileUriConversion.TryGetPath(uri, out string normalizedPath);

		return (uri, normalizedPath);
	}

	private static TextEditPayload CreateEdit(int startLine, int startCharacter, int endLine, int endCharacter, string newText) =>
		new(CreateRange(startLine, startCharacter, endLine, endCharacter), newText);

	private static RangePayload CreateRange(int startLine, int startCharacter, int endLine, int endCharacter) =>
		new(new PositionPayload(startLine, startCharacter), new PositionPayload(endLine, endCharacter));

	[TestMethod]
	public void ParseTextEdits_NullEdits_YieldsNoEdits() => Assert.IsEmpty(WorkspaceEditParser.ParseTextEdits(null, TestDocumentUris.Of("a.lua")));

	[TestMethod]
	public void ParseTextEdits_ParsesFormattingTextEdits()
	{
		IReadOnlyList<TextEdit> textEdits = WorkspaceEditParser.ParseTextEdits(
			PayloadTestHelpers.DeserializeTextEdits(
				new object[]
				{
					new
					{
						range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 0 } },
						newText = "local value = 1\r\n",
					},

					new { range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 4 } }, newText = "    " },
				}
			),

			TestDocumentUris.Of("a.lua")
		);

		Assert.HasCount(2, textEdits);
		Assert.AreEqual("local value = 1\r\n", textEdits[0].NewText);
		Assert.AreEqual(new TextPosition(0, 0), textEdits[0].Range.Start);
		Assert.AreEqual(new TextPosition(0, 0), textEdits[0].Range.End);
		Assert.AreEqual(new TextPosition(1, 0), textEdits[1].Range.Start);
		Assert.AreEqual(new TextPosition(1, 4), textEdits[1].Range.End);
	}

	[TestMethod]
	public void Parse_WithAServerThatEndsLinesAtUnicodeSeparators_ConvertsThePositionsToTheHostsLines()
	{
		// The server counts the next-line character as a line end, so its line 2 is the host's line 1.
		string text = "// note" + (char)0x85 + "int a;\r\nint b;";
		(string uri, _) = CreateTarget("a.cs");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[uri] =
				[
					CreateEdit(startLine: 1, startCharacter: 4, endLine: 1, endCharacter: 5, newText: "x"),
					CreateEdit(startLine: 2, startCharacter: 4, endLine: 2, endCharacter: 5, newText: "y"),
				],
			},

			documentChanges: null
		);

		var mapper = new ServerPositionMapper(LineTerminatorMode.Unicode, _ => text);
		WorkspaceEdit? edit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, positions: mapper);

		TextDocumentEdit documentEdit = Assert.ContainsSingle(edit!.DocumentEdits);

		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 12), new TextPosition(0, 13)), documentEdit.TextEdits[0].Range);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 4), new TextPosition(1, 5)), documentEdit.TextEdits[1].Range);
	}

	[TestMethod]
	public void Parse_WithAServerThatCountsLikeTheHost_KeepsThePositions()
	{
		(string uri, _) = CreateTarget("a.cs");

		var response = new WorkspaceEditPayload(
			changes: new Dictionary<string, IReadOnlyList<TextEditPayload>?>
			{
				[uri] = [CreateEdit(startLine: 1, startCharacter: 4, endLine: 1, endCharacter: 5, newText: "x")],
			},

			documentChanges: null
		);

		WorkspaceEdit? edit = WorkspaceEditParser.Parse(response, TestPaths.IdentityPolicy, positions: ServerPositionMapper.None);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(1, 4), new TextPosition(1, 5)),
			Assert.ContainsSingle(edit!.DocumentEdits).TextEdits[0].Range
		);
	}

	private static WorkspaceDocumentChangePayload CreateDocumentChange(string uri, params TextEditPayload[] edits)
	{
		return new(
			textDocument: new OptionalVersionedTextDocumentIdentifier(uri, Version: null),
			edits,
			kind: null,
			uri: null,
			oldUri: null,
			newUri: null
		);
	}
}
