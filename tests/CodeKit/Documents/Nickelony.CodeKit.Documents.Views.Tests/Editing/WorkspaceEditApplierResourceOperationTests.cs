using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Covers the file operations of a language-server edit and their order with the text edits.</summary>
[TestClass]
public sealed class WorkspaceEditApplierResourceOperationTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	private static TextEdit Insert(string text) => new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), text);

	private static TextDocumentEdit EditOf(string path, string insertedText) => new(TestDocumentUris.Of(path), [Insert(insertedText)]);

	private static WorkspaceEditApplier Applier(TestHost host, bool saves = true) =>
		new(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = saves });

	private static ResourceOperationResult Only(WorkspaceEditApplyResult result) => Assert.ContainsSingle(result.ResourceOperations);

	[TestMethod]
	public async Task ApplyAsync_ACreate_WritesAnEmptyFileAndLeavesNoDocumentTracked()
	{
		using var host = new TestHost();
		string path = host.PathOf("created.lua");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(path))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, result.Outcome);
		Assert.IsTrue(result.Plan.Succeeded);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.IsEmpty(result.Replacement!.TargetResults);
		Assert.AreEqual(string.Empty, File.ReadAllText(path));
		Assert.IsEmpty(host.Store.GetSnapshots());
		Assert.IsEmpty(result.OpenedDocuments);
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateInAFolderThatDoesNotExist_CreatesTheFolder()
	{
		using var host = new TestHost();
		string path = host.PathOf(Path.Combine("deep", "er", "created.lua"));

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(path))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome, Only(result).Failure?.Message);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateThenATextEditOfTheNewFile_AppliesInOrder()
	{
		using var host = new TestHost();
		string path = host.PathOf("created.lua");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(path)), EditOf(path, "return 1")]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual("return 1", File.ReadAllText(path));
		Assert.AreEqual(path, Assert.ContainsSingle(result.SavedDocuments).DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateOfAnExistingFile_FailsAndEndsTheEdit()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(host.First)), EditOf(host.Second, "-- ")]),
				TestContext.CancellationToken
			);

		ResourceOperationResult create = Only(result);

		Assert.AreEqual(ResourceOperationOutcome.Failed, create.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceExists, create.Failure?.Code);
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(TestHost.SecondText, File.ReadAllText(host.Second));
		Assert.IsEmpty(result.Plan.Targets);
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateOfAnExistingFileThatIgnoresIt_LeavesTheFileAndGoesOn()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(host.First)) { IgnoreIfExists = true }, EditOf(host.Second, "-- ")]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(ResourceOperationOutcome.Ignored, Only(result).Outcome);
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(host.First));
		Assert.AreEqual("-- " + TestHost.SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ApplyAsync_ACreateOfAFileThatAnotherProgramCreatesAfterTheLook_LeavesThatFile(bool ignoresExisting)
	{
		var fileSystem = new ScriptedDocumentFileSystem(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem);
		string path = host.PathOf("created.lua");
		int reads = 0;

		// The first read finds that the name is free, and the next one opens the new document.
		fileSystem.BeforeRead = read =>
		{
			if (read == path && ++reads == 2)
				File.WriteAllText(path, "of another program");

			return Task.CompletedTask;
		};

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(path)) { IgnoreIfExists = ignoresExisting }]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(ignoresExisting ? ResourceOperationOutcome.Ignored : ResourceOperationOutcome.Failed, Only(result).Outcome);
		Assert.AreEqual(ignoresExisting ? null : DocumentViewOperationFailureCodes.ResourceExists, Only(result).Failure?.Code);
		Assert.AreEqual("of another program", File.ReadAllText(path));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateOfAFileThatAnotherProgramCreatesRightBeforeTheWrite_LeavesThatFile()
	{
		var fileSystem = new ScriptedDocumentFileSystem(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem);
		string path = host.PathOf("created.lua");

		fileSystem.BeforeWrite = written => File.WriteAllTextAsync(written, "of another program", TestContext.CancellationToken);

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(path))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Failed, Only(result).Outcome);
		Assert.AreEqual("of another program", File.ReadAllText(path));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateThatOverwrites_WhoseSaveFails_LeavesTheFileAndNoDocument()
	{
		var fileSystem = new ScriptedDocumentFileSystem(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem);

		fileSystem.BeforeWrite = _ => throw new IOException("The disk is full.");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(host.First)) { Overwrite = true }]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Failed, Only(result).Outcome);
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(host.First));
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateOfAnExistingFileThatOverwrites_EmptiesTheFile()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(host.First)) { Overwrite = true, IgnoreIfExists = true }]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.AreEqual(string.Empty, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_ACreateOfAFolder_Fails()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(host.Root))]), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceIsFolder, Only(result).Failure?.Code);
	}

	[TestMethod]
	public async Task ApplyAsync_ARename_MovesTheFileAndTheTrackedDocumentFollows()
	{
		using var host = new TestHost();
		var view = new FakeDocumentView("view");

		await host.Coordinator.OpenWithViewAsync(host.First, view, s_openOptions);

		string moved = host.PathOf("moved.lua");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(moved))]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.IsFalse(File.Exists(host.First));
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(moved));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(moved), out _));
		Assert.IsNotNull(view.LastIdentityChange);
	}

	[TestMethod]
	public async Task ApplyAsync_FileOperationsOnFilesTheStoreDidNotTrack_LeaveNothingTrackedSoALaterOpenReadsTheFile()
	{
		using var host = new TestHost();

		string third = host.PathOf("third.lua");
		string moved = host.PathOf("moved.lua");
		string made = host.PathOf("made.lua");

		File.WriteAllText(third, "three");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([
					new RenameFile(TestDocumentUris.Of(host.Second), TestDocumentUris.Of(moved)),
					new CreateFile(TestDocumentUris.Of(third)) { IgnoreIfExists = true },
					new CreateFile(TestDocumentUris.Of(made)),
				]),

				TestContext.CancellationToken
			);

		Assert.HasCount(3, result.ResourceOperations);
		Assert.IsTrue(result.ResourceOperations.All(static operation => operation.Outcome != ResourceOperationOutcome.Failed));
		Assert.IsEmpty(host.Store.GetSnapshots());
		Assert.IsEmpty(result.OpenedDocuments);

		// A file another program changed since the edit is read again, instead of answered with the text the edit saw.
		File.WriteAllText(third, "three, changed by another program");

		DocumentViewCoordinatorOpenResult later = await host.Coordinator.OpenAsync(third, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, later.Outcome);
		Assert.AreEqual("three, changed by another program", later.Snapshot!.Content);
	}

	[TestMethod]
	public async Task ApplyAsync_FileOperationsOnADocumentWithAViewOrUnsavedChanges_KeepItTracked()
	{
		using var host = new TestHost();
		var view = new FakeDocumentView("view");

		await host.Coordinator.OpenWithViewAsync(host.First, view, s_openOptions);

		DocumentSnapshot dirty = (await host.Coordinator.OpenAsync(host.Second, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		await host.Coordinator.ReplaceAsync(new DocumentReplaceRequest(dirty.Identity, "typed", dirty.FileFormat), TestContext.CancellationToken);

		string movedFirst = host.PathOf("moved-first.lua");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([
					new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(movedFirst)),
					new CreateFile(TestDocumentUris.Of(host.Second)) { IgnoreIfExists = true },
				]),

				TestContext.CancellationToken
			);

		Assert.IsTrue(result.ResourceOperations.All(static operation => operation.Outcome != ResourceOperationOutcome.Failed));
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(movedFirst), out _));
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.Second), out DocumentSnapshot? kept));
		Assert.AreEqual("typed", kept.Content);
	}

	[TestMethod]
	public async Task ApplyAsync_ARenameOfAFileTheStoreDoesNotTrack_MovesIt()
	{
		using var host = new TestHost();
		string moved = host.PathOf("moved.lua");

		WorkspaceEditApplyResult result = await Applier(host, saves: false)
			.ApplyAsync(
				new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.Second), TestDocumentUris.Of(moved))]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.AreEqual(TestHost.SecondText, File.ReadAllText(moved));
		Assert.IsFalse(File.Exists(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ARenameThenATextEditAtTheNewUri_EditsTheMovedFile()
	{
		using var host = new TestHost();
		string moved = host.PathOf("moved.lua");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([
					EditOf(host.First, "-- before\n"),
					new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(moved)),
					EditOf(moved, "-- after\n"),
				]),

				TestContext.CancellationToken
			);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.HasCount(2, result.Replacement!.TargetResults);
		Assert.IsFalse(File.Exists(host.First));
		Assert.AreEqual("-- after\n-- before\n" + TestHost.FirstText, File.ReadAllText(moved));
	}

	[TestMethod]
	public async Task ApplyAsync_ARenameOntoAnExistingFile_FailsUnlessItOverwritesOrIgnores()
	{
		using var host = new TestHost();

		DocumentUri from = TestDocumentUris.Of(host.First);
		DocumentUri to = TestDocumentUris.Of(host.Second);

		WorkspaceEditApplyResult refused = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new RenameFile(from, to)]), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceExists, Only(refused).Failure?.Code);
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(TestHost.SecondText, File.ReadAllText(host.Second));

		WorkspaceEditApplyResult ignored = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new RenameFile(from, to) { IgnoreIfExists = true }]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Ignored, Only(ignored).Outcome);
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(host.First));

		WorkspaceEditApplyResult overwritten = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new RenameFile(from, to) { Overwrite = true, IgnoreIfExists = true }]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(overwritten).Outcome, Only(overwritten).Failure?.Message);
		Assert.IsFalse(File.Exists(host.First));
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ARenameOfAMissingFile_Fails()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.PathOf("missing.lua")), TestDocumentUris.Of(host.PathOf("x.lua")))]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceNotFound, Only(result).Failure?.Code);
	}

	[TestMethod]
	public async Task ApplyAsync_ARenameIntoAFolderThatDoesNotExist_MovesTheFile()
	{
		using var host = new TestHost();
		string moved = host.PathOf(Path.Combine("sub", "moved.lua"));

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(moved))]),
				TestContext.CancellationToken
			);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome, Only(result).Failure?.Message);
		Assert.AreEqual(TestHost.FirstText, File.ReadAllText(moved));
	}

	[TestMethod]
	public async Task ApplyAsync_ARenameOfAFolder_MovesItAndTheTrackedDocumentsBelow()
	{
		using var host = new TestHost();

		string folder = host.PathOf("pkg");
		string inner = Path.Combine(folder, "inner.lua");

		Directory.CreateDirectory(folder);
		File.WriteAllText(inner, "return 1");
		await host.Coordinator.OpenAsync(inner, s_openOptions, TestContext.CancellationToken);

		string moved = host.PathOf("pkg2");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(folder), TestDocumentUris.Of(moved))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome, Only(result).Failure?.Message);
		Assert.IsFalse(Directory.Exists(folder));
		Assert.IsTrue(File.Exists(Path.Combine(moved, "inner.lua")));
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(Path.Combine(moved, "inner.lua")), out _));
	}

	[TestMethod]
	public async Task ApplyAsync_ADelete_RemovesTheFileAndTheTrackedDocument()
	{
		using var host = new TestHost();
		var view = new FakeDocumentView("view");

		await host.Coordinator.OpenWithViewAsync(host.First, view, s_openOptions);

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.First))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome, Only(result).Failure?.Message);
		Assert.IsFalse(File.Exists(host.First));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
		Assert.AreEqual(1, view.CloseCount);
	}

	[TestMethod]
	public async Task ApplyAsync_ADeleteOfAFileTheStoreDoesNotTrack_RemovesIt()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.Second))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(result).Outcome);
		Assert.IsFalse(File.Exists(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ADeleteOfAMissingFile_FailsUnlessItIgnoresIt()
	{
		using var host = new TestHost();
		DocumentUri missing = TestDocumentUris.Of(host.PathOf("missing.lua"));

		WorkspaceEditApplyResult failed = await Applier(host).ApplyAsync(new WorkspaceEdit([new DeleteFile(missing)]), TestContext.CancellationToken);

		WorkspaceEditApplyResult ignored = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(missing) { IgnoreIfNotExists = true }]), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceNotFound, Only(failed).Failure?.Code);
		Assert.AreEqual(ResourceOperationOutcome.Ignored, Only(ignored).Outcome);
	}

	[TestMethod]
	public async Task ApplyAsync_ADeleteOfAFolder_NeedsTheRecursiveOption()
	{
		using var host = new TestHost();
		string folder = host.PathOf("pkg");

		Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, "inner.lua"), "return 1");

		WorkspaceEditApplyResult refused = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(folder))]), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceIsFolder, Only(refused).Failure?.Code);
		Assert.IsTrue(Directory.Exists(folder));

		WorkspaceEditApplyResult removed = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(folder)) { Recursive = true }]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Applied, Only(removed).Outcome, Only(removed).Failure?.Message);
		Assert.IsFalse(Directory.Exists(folder));
	}

	[TestMethod]
	public async Task ApplyAsync_ADeleteOfAFileWhoseViewHoldsEdits_FailsAndKeepsTheFile()
	{
		using var host = new TestHost();
		var view = new FakeDocumentView("held");

		await host.Coordinator.OpenWithViewAsync(host.First, view, s_openOptions);
		view.HasPendingEdits = true;

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.First))]), TestContext.CancellationToken);

		Assert.AreEqual(ResourceOperationOutcome.Failed, Only(result).Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewHoldsPendingEdits, Only(result).Failure?.Code);
		Assert.AreEqual(WorkspaceEditApplyOutcome.ResourceOperationFailed, result.Outcome);
		Assert.AreSame(Only(result).Failure, result.Failure);
		Assert.IsTrue(File.Exists(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_AFailedOperation_KeepsTheStepsBeforeItAndSkipsTheOnesAfter()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([
					EditOf(host.First, "-- one\n"),
					new DeleteFile(TestDocumentUris.Of(host.PathOf("missing.lua"))),
					EditOf(host.Second, "-- two\n"),
					new DeleteFile(TestDocumentUris.Of(host.Second)),
				]),

				TestContext.CancellationToken
			);

		Assert.AreEqual("-- one\n" + TestHost.FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(TestHost.SecondText, File.ReadAllText(host.Second));
		Assert.AreEqual(ResourceOperationOutcome.Failed, Only(result).Outcome);

		// A named cause outranks the earlier change: the failed step is the verdict, and the detail says what the steps before it did.
		Assert.AreEqual(WorkspaceEditApplyOutcome.ResourceOperationFailed, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.Replacement!.ChangedDocumentUris).LocalPath);
	}

	[TestMethod]
	public async Task ApplyAsync_ATextRunThatCannotBePlanned_EndsTheEditBeforeTheNextOperation()
	{
		using var host = new TestHost();
		var reversed = new TextEdit(new TextPositionRange(new TextPosition(0, 5), new TextPosition(0, 2)), "x");

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(
				new WorkspaceEdit([
					new DeleteFile(TestDocumentUris.Of(host.Second)),
					new TextDocumentEdit(TestDocumentUris.Of(host.First), [reversed]),
					new DeleteFile(TestDocumentUris.Of(host.First)),
				]),

				TestContext.CancellationToken
			);

		Assert.IsFalse(result.Plan.Succeeded);
		Assert.AreEqual(WorkspaceEditApplyOutcome.PlanRefused, result.Outcome);
		Assert.IsNull(result.Failure);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.InvalidRange, Assert.ContainsSingle(result.Plan.Issues).Kind);
		Assert.IsFalse(File.Exists(host.Second));
		Assert.IsTrue(File.Exists(host.First));
		Assert.AreEqual(ResourceOperationOutcome.Applied, Assert.ContainsSingle(result.ResourceOperations).Outcome);
	}

	[TestMethod]
	public async Task ApplyAsync_ACanceledTokenBeforeAnOperation_FailsItWithoutTouchingTheFile()
	{
		using var host = new TestHost();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.First))]), canceled.Token);

		Assert.AreEqual(ResourceOperationOutcome.Failed, Only(result).Outcome);
		Assert.AreEqual("Canceled", Only(result).Failure?.Code);

		// The canceled step is no failure of the edit: nothing changed, so the verdict is the cancellation.
		Assert.AreEqual(WorkspaceEditApplyOutcome.Canceled, result.Outcome);
		Assert.AreSame(Only(result).Failure, result.Failure);
		Assert.IsTrue(File.Exists(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_ATargetThatIsNoLocalFile_FailsTheOperation()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.NonFile)]), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewOperationFailureCodes.ResourceNotLocal, Only(result).Failure?.Code);
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditOfTextAlone_ReportsNoFileOperation()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host)
			.ApplyAsync(new WorkspaceEdit([EditOf(host.First, "-- ")]), TestContext.CancellationToken);

		Assert.IsEmpty(result.ResourceOperations);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
	}

	private sealed class TestHost : IDisposable
	{
		internal const string FirstText = "local value = 1";
		internal const string SecondText = "return value";

		private readonly TemporaryFolder _directory = new();

		internal TestHost(IDocumentFileSystem? fileSystem = null)
		{
			First = PathOf("first.lua");
			Second = PathOf("second.lua");

			File.WriteAllText(First, FirstText);
			File.WriteAllText(Second, SecondText);

			Store = new DocumentStore(fileSystem ?? new LocalDocumentFileSystem());

			Coordinator = new DocumentViewCoordinator(
				Store,

				new ScriptedUiDispatcher(action =>
				{
					action();
					return Task.CompletedTask;
				})
			);
		}

		internal string First { get; }

		internal string Second { get; }

		internal string Root => _directory.Path;

		internal DocumentStore Store { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal string PathOf(string name) => Path.Combine(_directory.Path, name);

		public void Dispose() => _directory.Dispose();
	}
}
