using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers the undo group that a workspace edit records: the text of files no recorder carries, created,
/// renamed and deleted files, and barriers.
/// </summary>
[TestClass]
public sealed class WorkspaceEditRecordingTests
{
	private const string FirstText = "local value = 1";
	private const string SecondText = "return value";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	private static TextEdit Insert(string text) => new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), text);

	private static TextDocumentEdit InsertInto(string path, string text) => new(TestDocumentUris.Of(path), [Insert(text)]);

	[TestMethod]
	public async Task AnEditOverTwoFiles_UndoesAndRedoesAsOneStep()
	{
		using var host = new TestHost();

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));

		Assert.AreSequenceEqual(["Rename symbol"], [.. host.HistoryOf(host.First).UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. host.HistoryOf(host.Second).UndoSteps.Select(step => step.Description)]);

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.First), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.IsFalse(host.HistoryOf(host.Second).CanUndo);

		UndoResult redone = await host.Histories.RedoAsync(host.HistoryOf(host.Second), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
		Assert.AreEqual("-- b\n" + SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task AnEdit_BelongsToTheAuthorThatTheHostNames_AndIsAStepOfItsOwnInTheGroupOfAnotherOne()
	{
		using var host = new TestHost(resolveAuthor: () => "ada");

		using (host.Histories.UndoTracker.BeginGroup("Clean up", "ada"))
			await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		using (host.Histories.UndoTracker.BeginGroup("Clean up", "grace"))
			await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.Second, "-- b\n")]), TestContext.CancellationToken);

		UndoStep joined = host.HistoryOf(host.First).UndoSteps.Single();
		UndoStep own = host.HistoryOf(host.Second).UndoSteps.Single();

		Assert.AreEqual(("Clean up", "ada"), (joined.Description, joined.Authors.Single()));
		Assert.AreEqual(("Rename symbol", "ada"), (own.Description, own.Authors.Single()));
	}

	[TestMethod]
	public async Task AnEdit_InTheGroupOfAnotherAuthorThatChangedItsFile_IsRefused()
	{
		using var host = new TestHost(resolveAuthor: () => "ada");
		UndoHistory first = host.HistoryOf(host.First);

		using (host.Histories.UndoTracker.BeginGroup("Clean up", "grace"))
		{
			first.Record(host.Histories.CreateTextEntry(first, "Trim", " " + FirstText, FirstText));

			WorkspaceEditApplyResult refused = await host.ApplyAsync(
				new WorkspaceEdit([InsertInto(host.First, "-- a\n")]),
				TestContext.CancellationToken
			);

			Assert.AreEqual(WorkspaceEditPlanIssueKind.ChangeInProgress, refused.Plan.Issues.Single().Kind);
		}

		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreSequenceEqual(["Clean up"], [.. first.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task AnEditWithoutAnAuthor_BelongsToTheAuthorOfTheGroupAroundIt()
	{
		using var host = new TestHost();

		using (host.Histories.UndoTracker.BeginGroup("Clean up", "grace"))
			await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		Assert.AreSequenceEqual(["grace"], host.HistoryOf(host.First).UndoSteps.Single().Authors);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task AnEditOverTwoFiles_FollowsAFileToItsNewNameAndLeavesTheOldFile(bool isSaveAs)
	{
		using var host = new TestHost();
		string moved = host.PathOf("moved.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		await host.MoveAsync(host.First, moved, isSaveAs);
		File.WriteAllText(host.First, "-- a\n" + FirstText);

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.Second), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(FirstText, File.ReadAllText(moved));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First), "The file that has the old name now is another one.");

		UndoResult redone = await host.Histories.RedoAsync(host.HistoryOf(moved), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(moved));
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task AFileThatTheEditCreated_IsNotDeletedUnderItsOldNameOnceItsDocumentWasSavedAsAnotherFile()
	{
		using var host = new TestHost();
		string created = host.PathOf("created.lua");
		string moved = host.PathOf("moved.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created)), InsertInto(created, "return 1"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		await host.MoveAsync(created, moved, isSaveAs: true);

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(host.Second), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.IsTrue(host.HistoryOf(host.Second).CanUndo);
		Assert.AreEqual("return 1", File.ReadAllText(created));
		Assert.AreEqual("return 1", File.ReadAllText(moved));
	}

	[TestMethod]
	public async Task AFileThatTheEditRenamed_CountsAsMovedOnlyWhenItHasAThirdName()
	{
		using var host = new TestHost();
		string renamed = host.PathOf("renamed.lua");
		string moved = host.PathOf("moved.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(renamed))]),
			TestContext.CancellationToken
		);

		await host.MoveAsync(renamed, moved, isSaveAs: true);

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(moved), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(renamed));
		Assert.IsFalse(File.Exists(host.First));
	}

	[TestMethod]
	public async Task ARenameFollowedByAnEditOfTheNewName_MovesTheFileBackAndRestoresItsText()
	{
		using var host = new TestHost();
		string renamed = host.PathOf("renamed.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(renamed)), InsertInto(renamed, "-- moved\n")]),
			TestContext.CancellationToken
		);

		Assert.IsFalse(File.Exists(host.First));
		Assert.AreEqual("-- moved\n" + FirstText, File.ReadAllText(renamed));

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(renamed), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsFalse(File.Exists(renamed));
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));

		UndoResult redone = await host.Histories.RedoAsync(host.HistoryOf(host.First), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.IsFalse(File.Exists(host.First));
		Assert.AreEqual("-- moved\n" + FirstText, File.ReadAllText(renamed));
	}

	[TestMethod]
	public async Task ACreatedFileWithText_IsDeletedByTheUndoAndCreatedAgainByTheRedo()
	{
		using var host = new TestHost();
		string created = host.PathOf("created.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created)), InsertInto(created, "return 1")]),
			TestContext.CancellationToken
		);

		Assert.AreEqual("return 1", File.ReadAllText(created));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(host.HistoryOf(created), TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(File.Exists(created));

		UndoResult redone = await host.Histories.RedoAsync(host.HistoryOf(created), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("return 1", File.ReadAllText(created));
	}

	[TestMethod]
	public async Task AFolderThatTheEditMade_GoesWithTheUndoOnceNothingIsLeftInIt()
	{
		using var host = new TestHost();

		string folder = host.PathOf("new");
		string inside = Path.Combine(folder, "deep");
		string created = Path.Combine(inside, "created.lua");
		string foreign = Path.Combine(folder, "foreign.lua");

		await host.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created))]), TestContext.CancellationToken);

		UndoHistory history = host.HistoryOf(created);
		File.WriteAllText(foreign, "return 1");

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(Directory.Exists(inside));
		Assert.AreEqual("return 1", File.ReadAllText(foreign));

		UndoResult redone = await host.Histories.RedoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.IsTrue(File.Exists(created));

		File.Delete(foreign);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(Directory.Exists(folder));
	}

	[TestMethod]
	public async Task AFolderThatSomebodyElseMadeAfterTheUndo_StaysWhenTheEditIsUndoneAgain()
	{
		using var host = new TestHost();

		string folder = host.PathOf("new");
		string created = Path.Combine(folder, "created.lua");

		await host.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created))]), TestContext.CancellationToken);

		UndoHistory history = host.HistoryOf(created);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(Directory.Exists(folder));

		_ = Directory.CreateDirectory(folder);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(File.Exists(created));
		Assert.IsTrue(Directory.Exists(folder));
	}

	[TestMethod]
	public async Task AFolderRename_MovesTheFolderBackAndAgain()
	{
		using var host = new TestHost();

		string folder = host.PathOf("lib");
		string inside = Path.Combine(folder, "util.lua");

		Directory.CreateDirectory(folder);
		File.WriteAllText(inside, "return {}");

		string moved = host.PathOf("modules");

		await host.ApplyAsync(
			new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(folder), TestDocumentUris.Of(moved))]),
			TestContext.CancellationToken
		);

		Assert.IsTrue(File.Exists(Path.Combine(moved, "util.lua")));

		UndoHistory history = host.HistoryOf(moved);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsTrue(File.Exists(inside));
		Assert.IsFalse(Directory.Exists(moved));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(Directory.Exists(folder));
		Assert.IsTrue(File.Exists(Path.Combine(moved, "util.lua")));
	}

	[TestMethod]
	public async Task AFileTypedInSinceTheEdit_RefusesTheUndoAndNamesTheBlocker()
	{
		using var host = new TestHost();

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		UndoHistory second = host.HistoryOf(host.Second);

		second.Record(UndoEntryFactory.Create("Typing", () => { }, () => { }));

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(host.First), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreSame(second, refused.BlockingStep?.History);
		Assert.AreEqual("Typing", refused.BlockingStep?.Description);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task AFileChangedOnDiskSinceTheEdit_BlocksTheUndoAndKeepsTheStep()
	{
		using var host = new TestHost();

		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);
		await host.TypeAsync(host.First, "changed by someone else");

		UndoHistory history = host.HistoryOf(host.First);
		UndoResult refused = await host.Histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.Contains("first.lua", refused.Message!);

		Assert.IsTrue(history.CanUndo);
		Assert.AreEqual("changed by someone else", File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task ACreatedFileThatWasDeletedSinceTheEdit_MakesTheUndoRefuse()
	{
		using var host = new TestHost();
		string created = host.PathOf("created.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created)), InsertInto(created, "return 1")]),
			TestContext.CancellationToken
		);

		await host.CloseAsync(created);
		File.Delete(created);

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(created), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
	}

	// The store has not heard of the write yet, so only the delete finds it.
	[TestMethod]
	public async Task ACreatedFileThatAnotherProgramWroteMeanwhile_StaysAndTheUndoSaysWhy()
	{
		using var host = new TestHost();
		string created = host.PathOf("created.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created)), InsertInto(created, "return 1")]),
			TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(created, new FakePublishingView("editor"), s_openOptions, TestContext.CancellationToken);
		File.WriteAllText(created, "written by another program");

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(created), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("'created.lua' could not be deleted, because another program changed the file.", refused.Message);
		Assert.AreEqual("written by another program", File.ReadAllText(created));
	}

	[TestMethod]
	public async Task ADeletedTextFile_ComesBackThroughTheUndoAndGoesAgainThroughTheRedo()
	{
		using var host = new TestHost();

		await host.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.Second))]), TestContext.CancellationToken);

		Assert.IsFalse(File.Exists(host.Second));

		UndoHistory history = host.HistoryOf(host.Second);

		UndoResult undone = await host.Histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));

		UndoResult redone = await host.Histories.RedoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.IsFalse(File.Exists(host.Second));
	}

	[TestMethod]
	public async Task ADeletedFileAboveTheKeptLimit_RecordsABarrier()
	{
		using var host = new TestHost(maxKeptContentBytes: 4);

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), new DeleteFile(TestDocumentUris.Of(host.Second))]),
			TestContext.CancellationToken
		);

		UndoResult result = await host.Histories.UndoAsync(host.HistoryOf(host.Second), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NothingToApply, result.Outcome);
		Assert.Contains("a file that the edit deleted", result.Message!);
		Assert.IsFalse(File.Exists(host.Second));
	}

	[TestMethod]
	public async Task ADeletedFolder_EndsTheHistoriesOfItsFiles()
	{
		using var host = new TestHost();

		string folder = host.PathOf("lib");
		string inside = Path.Combine(folder, "util.lua");

		Directory.CreateDirectory(folder);
		File.WriteAllText(inside, "return {}");

		UndoHistory insideHistory = host.HistoryOf(inside);

		insideHistory.Record(UndoEntryFactory.Create("Typing", () => { }, () => { }));

		await host.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(folder)) { Recursive = true }]), TestContext.CancellationToken);

		Assert.IsFalse(Directory.Exists(folder));
		Assert.IsFalse(insideHistory.CanUndo);
	}

	[TestMethod]
	public async Task EachEditOfTheCallingGroup_JoinsOneStep()
	{
		using var host = new TestHost();

		using (host.Histories.UndoTracker.BeginGroup("Fix all"))
		{
			await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- 1\n")]), TestContext.CancellationToken);
			await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.Second, "-- 2\n")]), TestContext.CancellationToken);
		}

		Assert.AreSequenceEqual(["Fix all"], [.. host.HistoryOf(host.First).UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(host.HistoryOf(host.First), TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task AnEditThatNamedItsTextAndRecordedNothing_AddsNoStep()
	{
		using var host = new TestHost();

		await host.ApplyAsync(new WorkspaceEdit([]), TestContext.CancellationToken);

		Assert.IsFalse(host.HistoryOf(host.First).CanUndo);
	}

	[TestMethod]
	public async Task ADocumentThatAViewShows_ReachesTheStoreThroughTheStepOfAnApplyWithNoRecorder()
	{
		using var host = new TestHost(saveUnattachedDocuments: false);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.First,
			view,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		Assert.AreEqual("-- a\n" + FirstText, view.Text);

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.First), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(FirstText, view.Text);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task AShownFileThatTheEditChangesAndDeletes_ComesBackWithItsTextAndNoUnsavedDocument()
	{
		using var host = new TestHost();

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.First,
			new FakePublishingView("editor"),
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), new DeleteFile(TestDocumentUris.Of(host.First))]),
			TestContext.CancellationToken
		);

		UndoHistory history = host.HistoryOf(host.First);

		// The deletion closed the view, so nobody could save a document that the undo leaves unsaved.
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.IsEmpty(host.Store.GetSnapshots());

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(File.Exists(host.First));
	}

	[TestMethod]
	public async Task AViewThatTypedSinceTheEdit_BlocksTheUndo()
	{
		using var host = new TestHost(saveUnattachedDocuments: false);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.First,
			view,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		view.Type(view.Text + "typed after the edit");

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(host.First), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("-- a\n" + FirstText + "typed after the edit", view.Text);
	}

	[TestMethod]
	public async Task ACancellationAfterTheFirstFile_DoesNotStopAnUndoOrARedoThatHasChangedAFile()
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());

		using var host = new TestHost(fileSystem: fileSystem);

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		await host.CloseAsync(host.First);
		await host.CloseAsync(host.Second);

		using var undoSource = new CancellationTokenSource();

		fileSystem.AfterWrite = _ => undoSource.Cancel();

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.First), undoSource.Token);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));

		using var redoSource = new CancellationTokenSource();

		fileSystem.AfterWrite = _ => redoSource.Cancel();

		UndoResult redone = await host.Histories.RedoAsync(host.HistoryOf(host.First), redoSource.Token);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
		Assert.AreEqual("-- b\n" + SecondText, File.ReadAllText(host.Second));
	}

	// A file watcher reloads a document whenever its file changed, also in the moment in which the edit or its undo works on it.
	[TestMethod]
	[DataRow("text")]
	[DataRow("creation")]
	[DataRow("deletion")]
	[DataRow("rename")]
	[DataRow("folder")]
	public async Task AReloadOfAFile_HoldsTheEditAndItsUndoUpAndFailsNeither(string change)
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());

		using var host = new TestHost(fileSystem: fileSystem);

		string folder = host.PathOf("lib");
		string inside = Path.Combine(folder, "util.lua");
		string moved = change == "folder" ? host.PathOf("modules") : host.PathOf("moved.lua");

		_ = Directory.CreateDirectory(folder);
		File.WriteAllText(inside, FirstText);

		(string before, string after, WorkspaceEdit edit) = change switch
		{
			"text" => (host.First, host.First, new WorkspaceEdit([InsertInto(host.First, "-- a\n")])),
			"creation" => (moved, moved, new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(moved)), InsertInto(moved, "-- a\n")])),
			"deletion" => (host.First, host.First, new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.First))])),
			"rename" => (host.First, moved, new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(moved))])),
			_ => (inside, Path.Combine(moved, "util.lua"), new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(folder), TestDocumentUris.Of(moved))])),
		};

		string[] unchanged = ReadAll();

		WorkspaceEditApplyResult applied = await DuringAReloadAsync(before, () => host.ApplyAsync(edit, TestContext.CancellationToken));

		Assert.IsTrue(applied.Succeeded, applied.Failure?.Message);
		Assert.IsEmpty(applied.FailedSaves);

		string[] edited = ReadAll();
		UndoHistory history = host.HistoryOf(change == "folder" ? moved : after);

		UndoResult undone = await DuringAReloadAsync(after, () => host.Histories.UndoAsync(history, TestContext.CancellationToken).AsTask());

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreSequenceEqual(unchanged, ReadAll());

		UndoResult redone = await DuringAReloadAsync(before, () => host.Histories.RedoAsync(history, TestContext.CancellationToken).AsTask());

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreSequenceEqual(edited, ReadAll());

		string[] ReadAll() => [.. new[] { before, after }.Select(path => File.Exists(path) ? File.ReadAllText(path) : "none")];

		Task<TResult> DuringAReloadAsync<TResult>(string path, Func<Task<TResult>> runAsync) =>
			File.Exists(path) ? RunDuringAReloadAsync(host, fileSystem, path, runAsync) : runAsync();
	}

	// The reload that the delete waited for brought a text that nobody agreed to lose.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ADeletionThatWaitsForAReload_WithNewerText_FailsAndKeepsTheFile(bool isFolder)
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());

		using var host = new TestHost(fileSystem: fileSystem);

		string folder = host.PathOf("lib");
		string inside = Path.Combine(folder, "util.lua");

		_ = Directory.CreateDirectory(folder);
		File.WriteAllText(inside, FirstText);

		var edit = new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(isFolder ? folder : inside)) { Recursive = isFolder }]);

		WorkspaceEditApplyResult applied = await RunDuringAReloadAsync(
			host,
			fileSystem,
			inside,
			() => host.ApplyAsync(edit, TestContext.CancellationToken),
			newText: "newer text"
		);

		Assert.AreEqual(WorkspaceEditApplyOutcome.ResourceOperationFailed, applied.Outcome);
		Assert.AreEqual("newer text", File.ReadAllText(inside));
	}

	// The close loses no text, so it closes the document whatever the reload brought.
	[TestMethod]
	public async Task ACloseThatWaitsForAReload_WithNewerText_StopsTrackingTheDocument()
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());

		using var host = new TestHost(fileSystem: fileSystem);

		DocumentSnapshot opened = (await host.Coordinator.OpenAsync(host.First, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentCloseResult> closed = await RunDuringAReloadAsync(
			host,
			fileSystem,
			host.First,
			() => host.Coordinator.CloseWhenFreeAsync(opened, TestContext.CancellationToken),
			newText: "newer text"
		);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closed.StoreResult?.Outcome);
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	// The save that it waited for wrote the same text, so the file is not the one of the request any more and is no other one either.
	[TestMethod]
	public async Task ASaveThatWaitsForAnotherSave_IsNoConflictWithTheFileThatItWrote()
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());

		using var host = new TestHost(fileSystem: fileSystem);

		DocumentSnapshot opened = (await host.Coordinator.OpenAsync(host.First, s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot typed = host.Store.Replace(new DocumentReplaceRequest(opened.Identity, "typed", opened.FileFormat)).Snapshot!;

		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.BeforeWrite = _ => release.Task;

		Task<DocumentSaveResult> other = host.Store.SaveAsync(new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp), TestContext.CancellationToken);
		fileSystem.BeforeWrite = null;

		Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> waiting = host.Coordinator.SaveWhenFreeAsync(typed, TestContext.CancellationToken);

		await Task.Delay(millisecondsDelay: 100, TestContext.CancellationToken);
		release.SetResult();

		Assert.AreEqual(DocumentSaveOutcome.Saved, (await other).Outcome);
		Assert.AreEqual(DocumentSaveOutcome.Saved, (await waiting).StoreResult?.Outcome);
		Assert.AreEqual("typed", File.ReadAllText(host.First));
	}

	// The check of the step is old once the run waited, whether the change writes a text or deletes the file.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AStepThatWaitsForAReload_WithNewerText_KeepsTheFile(bool isDeletion)
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem: fileSystem);

		await host.ApplyAsync(
			new WorkspaceEdit([isDeletion ? new DeleteFile(TestDocumentUris.Of(host.First)) : InsertInto(host.First, "-- a\n")]),
			TestContext.CancellationToken
		);

		UndoHistory history = host.HistoryOf(host.First);

		// The deletion runs again as a redo.
		if (isDeletion)
			await history.UndoAsync(TestContext.CancellationToken);

		UndoResult result = await RunDuringAReloadAsync(
			host,
			fileSystem,
			host.First,
			() => (isDeletion ? history.RedoAsync(TestContext.CancellationToken) : history.UndoAsync(TestContext.CancellationToken)).AsTask(),
			newText: "newer text"
		);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome, result.Message);
		Assert.AreEqual("newer text", File.ReadAllText(host.First));
	}

	[TestMethod]
	[DataRow("text")]
	[DataRow("deletion")]
	[DataRow("creation")]
	public async Task AStepThatCannotWriteItsFirstFile_IsRefusedAndRunsOnceItCan(string change)
	{
		var fileSystem = new ScriptedDocumentFileSystem(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem: fileSystem);
		string created = host.PathOf("created.lua");

		WorkspaceChange operation = change switch
		{
			"text" => InsertInto(host.First, "-- a\n"),
			"deletion" => new DeleteFile(TestDocumentUris.Of(host.First)),
			_ => new CreateFile(TestDocumentUris.Of(created)),
		};

		await host.ApplyAsync(new WorkspaceEdit([operation]), TestContext.CancellationToken);
		await host.CloseAsync(host.First);

		UndoHistory history = host.HistoryOf(change == "creation" ? created : host.First);

		// The undo of a creation deletes the file, so the redo is what writes it.
		if (change == "creation")
			await history.UndoAsync(TestContext.CancellationToken);

		string before = ReadFiles();

		fileSystem.BeforeWrite = _ => throw new IOException("The disk is full.");

		UndoResult refused = await RunAsync();

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome, refused.Message);
		Assert.AreEqual(before, ReadFiles());
		Assert.IsEmpty(host.Store.GetSnapshots());

		fileSystem.BeforeWrite = null;

		UndoResult applied = await RunAsync();

		Assert.AreEqual(UndoOutcome.Applied, applied.Outcome, applied.Message);
		Assert.AreEqual(change == "creation" ? string.Empty : FirstText, File.ReadAllText(change == "creation" ? created : host.First));

		ValueTask<UndoResult> RunAsync() =>
			change == "creation" ? history.RedoAsync(TestContext.CancellationToken) : history.UndoAsync(TestContext.CancellationToken);

		string ReadFiles() =>
			string.Join('\n', new[] { host.First, created }.Select(path => File.Exists(path) ? File.ReadAllText(path) : "none"));
	}

	// Each change to the disk fails once, one after the other, until the step has none left that could.
	[TestMethod]
	[DataRow("deletions", false)]
	[DataRow("deletions", true)]
	[DataRow("moves", false)]
	[DataRow("moves", true)]
	[DataRow("texts", false)]
	[DataRow("texts", true)]
	public async Task AStepWhoseChangeFails_TakesBackWhatItDidAndRunsOnceItCan(string edit, bool isRedo)
	{
		for (int failing = 0; ; failing++)
		{
			var fileSystem = new ScriptedDocumentFileSystem(new LocalDocumentFileSystem());
			using var host = new TestHost(fileSystem: fileSystem);

			string made = host.PathOf(Path.Combine("made", "first.lua"));
			string folder = host.PathOf("folder");
			string renamed = host.PathOf("renamed");
			_ = Directory.CreateDirectory(folder);
			File.WriteAllText(Path.Combine(folder, "inner.lua"), "inner");

			WorkspaceChange[] changes = edit switch
			{
				"deletions" => [new DeleteFile(TestDocumentUris.Of(host.First)), new DeleteFile(TestDocumentUris.Of(host.Second))],

				"moves" =>
				[
					new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(made)),
					new RenameFile(TestDocumentUris.Of(host.Second), TestDocumentUris.Of(made)) { Overwrite = true },
					new RenameFile(TestDocumentUris.Of(folder), TestDocumentUris.Of(renamed)),
					InsertInto(Path.Combine(renamed, "inner.lua"), "-- a\n"),
				],

				_ => [InsertInto(host.First, "-- a\n"), new CreateFile(TestDocumentUris.Of(made)), InsertInto(host.Second, "-- b\n")],
			};

			string first = host.ReadFiles();
			Assert.IsTrue((await host.ApplyAsync(new WorkspaceEdit(changes), TestContext.CancellationToken)).Succeeded);
			string second = host.ReadFiles();

			foreach (DocumentSnapshot open in host.Store.GetSnapshots())
				await host.CloseAsync(open.DocumentUri.LocalPath!);

			UndoHistory history = host.HistoryOf(edit == "moves" ? made : host.First);

			if (isRedo)
				Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);

			int change = 0;
			fileSystem.BeforeChange = () =>
			{
				if (change++ == failing)
					throw new IOException("The device failed.");
			};

			UndoResult failed = await RunAsync();
			string label = $"the change {failing}: {failed.Message}";

			if (change <= failing)
			{
				Assert.AreEqual(UndoOutcome.Applied, failed.Outcome, label);
				Assert.IsGreaterThan(1, failing);
				return;
			}

			Assert.AreEqual(UndoOutcome.Refused, failed.Outcome, label);
			Assert.AreEqual(isRedo ? first : second, host.ReadFiles(), label);
			Assert.IsEmpty(host.Store.GetSnapshots(), label);

			UndoResult applied = await RunAsync();

			Assert.AreEqual(UndoOutcome.Applied, applied.Outcome, $"{label} {applied.Message}");
			Assert.AreEqual(isRedo ? second : first, host.ReadFiles(), label);

			ValueTask<UndoResult> RunAsync() =>
				isRedo ? history.RedoAsync(TestContext.CancellationToken) : history.UndoAsync(TestContext.CancellationToken);
		}
	}

	[TestMethod]
	public async Task AnUndo_WhoseFileAnotherProgramWritesBeforeTheSave_IsRefusedAndLeavesNoDocumentWithTheOldText()
	{
		var fileSystem = new ScriptedDocumentFileSystem(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem: fileSystem);

		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);
		await host.CloseAsync(host.First);

		fileSystem.BeforeWrite = path => File.WriteAllTextAsync(path, "newer text", TestContext.CancellationToken);

		UndoResult undone = await host.HistoryOf(host.First).UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, undone.Outcome, undone.Message);
		Assert.AreEqual("newer text", File.ReadAllText(host.First));

		DocumentViewCoordinatorOpenResult opened = await host.Coordinator.OpenAsync(host.First, s_openOptions, TestContext.CancellationToken);
		Assert.AreEqual("newer text", opened.Snapshot?.Content);
	}

	[TestMethod]
	public async Task TheUndoAndTheRedoOfARename_LeaveNoDocumentTracked()
	{
		using var host = new TestHost();
		string moved = host.PathOf("moved.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(moved))]),
			TestContext.CancellationToken
		);

		UndoHistory history = host.HistoryOf(moved);

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsEmpty(host.Store.GetSnapshots());

		Assert.AreEqual(UndoOutcome.Applied, (await history.RedoAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsEmpty(host.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task TheRedoOfADeletion_OfAFileWithAnotherText_IsRefusedAndKeepsTheFile()
	{
		using var host = new TestHost();

		await host.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.First))]), TestContext.CancellationToken);

		UndoHistory history = host.HistoryOf(host.First);
		await history.UndoAsync(TestContext.CancellationToken);

		File.WriteAllText(host.First, "newer text");

		UndoResult redone = await history.RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, redone.Outcome);
		Assert.AreEqual("newer text", File.ReadAllText(host.First));
	}

	// The history remembers what its entries left in the file, and a later edit leaves something else there.
	[TestMethod]
	public async Task AnEditAfterARedo_IsNoForeignChangeForAViewThatOpensLater()
	{
		using var host = new TestHost();

		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		UndoHistory history = host.HistoryOf(host.First);

		await history.UndoAsync(TestContext.CancellationToken);
		await history.RedoAsync(TestContext.CancellationToken);
		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- b\n")]), TestContext.CancellationToken);
		await host.Coordinator.OpenWithViewAsync(host.First, new FakePublishingView("editor"), s_openOptions, TestContext.CancellationToken);

		Assert.HasCount(2, history.UndoSteps, history.BarrierDescription);
	}

	// Two entries of one group wait one after the other, so the check of the second is old by the time it runs.
	[TestMethod]
	public async Task ATextEntry_WhoseDocumentGetsNewerTextWhileTheStepRuns_KeepsTheNewerText()
	{
		using var host = new TestHost();

		await host.Coordinator.OpenAsync(host.First, s_openOptions, TestContext.CancellationToken);

		UndoHistory history = host.HistoryOf(host.First);

		await host.TypeAsync(host.First, "typed");

		using (host.Histories.UndoTracker.BeginGroup("Both"))
		{
			history.Record(host.Histories.CreateTextEntry(history, "Typing", FirstText, "typed"));

			// The last entry is undone first, and another program writes while it runs.
			history.Record(UndoEntryFactory.Create("Slow", () => host.TypeAsync(host.First, "newer text").GetAwaiter().GetResult(), () => { }));
		}

		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreNotEqual(UndoOutcome.Applied, undone.Outcome);
		Assert.AreEqual("newer text", File.ReadAllText(host.First));
		Assert.AreEqual("newer text", host.Store.GetSnapshots().Single().Content);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[DataRow("text")]
	[DataRow("rename")]
	[DataRow("move")]
	[DataRow("folder move")]
	[DataRow("creation")]
	[DataRow("creation in a new folder")]
	[DataRow("deletion")]
	public async Task AFileThatMayNotChange_RefusesTheUndoAndTheRedoBeforeTheOtherFilesChange(string change)
	{
		if (OperatingSystem.IsWindows())
			return;

		if (Environment.IsPrivilegedProcess)
			Assert.Inconclusive("A privileged process may change every folder.");

		using var host = new TestHost();

		string folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(host.First)!, "locked")).FullName;
		string locked = Path.Combine(folder, "c.lua");
		File.WriteAllText(locked, "return 3");
		_ = Directory.CreateDirectory(Path.Combine(folder, "sub"));

		WorkspaceChange[] operations = change switch
		{
			"text" => [InsertInto(locked, "-- c\n")],
			"rename" => [new RenameFile(TestDocumentUris.Of(locked), TestDocumentUris.Of(Path.Combine(folder, "d.lua")))],
			"move" => [new RenameFile(TestDocumentUris.Of(locked), TestDocumentUris.Of(host.PathOf("d.lua")))],
			"folder move" => [new RenameFile(TestDocumentUris.Of(Path.Combine(folder, "sub")), TestDocumentUris.Of(host.PathOf("sub")))],
			"creation" => [new CreateFile(TestDocumentUris.Of(Path.Combine(folder, "d.lua")))],
			"creation in a new folder" => [new CreateFile(TestDocumentUris.Of(Path.Combine(folder, "new", "d.lua")))],
			_ => [new DeleteFile(TestDocumentUris.Of(locked))],
		};

		// An undo runs the changes backwards, so each direction has a file that it would change before the locked one.
		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), .. operations, InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		// A folder that the edit made in the locked one may lose its file, and it stays then because it blocks no step.
		if (change != "creation in a new folder")
		{
			UndoResult refused = await RunLockedAsync(() => host.Histories.UndoAsync(host.HistoryOf(host.Second), TestContext.CancellationToken));

			Assert.AreEqual(UndoOutcome.Refused, refused.Outcome, refused.Message);
			Assert.Contains("may not change it", refused.Message!);
			Assert.AreEqual("-- b\n" + SecondText, File.ReadAllText(host.Second));
		}

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.Second), TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);

		UndoResult redone = await RunLockedAsync(() => host.Histories.RedoAsync(host.HistoryOf(host.First), TestContext.CancellationToken));

		Assert.AreEqual(UndoOutcome.Refused, redone.Outcome, redone.Message);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));

		async Task<UndoResult> RunLockedAsync(Func<ValueTask<UndoResult>> run)
		{
			const UnixFileMode readable = UnixFileMode.UserRead | UnixFileMode.UserExecute;
			File.SetUnixFileMode(folder, readable);

			try
			{
				return await run();
			}
			finally
			{
				File.SetUnixFileMode(folder, readable | UnixFileMode.UserWrite);
			}
		}
	}

	// Holds the reload of a file while the call starts, and writes the file as another program does while the call waits.
	private static async Task<TResult> RunDuringAReloadAsync<TResult>(
		TestHost host,
		ScriptedDocumentFileSystem fileSystem,
		string path,
		Func<Task<TResult>> runAsync,
		string? newText = null
	)
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DocumentSnapshot snapshot = (await host.Coordinator.OpenAsync(path, s_openOptions)).Snapshot!;

		fileSystem.BeforeRead = _ => release.Task;
		Task reload = host.Coordinator.ReloadAsync(new DocumentReloadRequest(snapshot.Identity));
		fileSystem.BeforeRead = null;

		Task<TResult> run = runAsync();

		await Task.Delay(millisecondsDelay: 100);

		if (newText is not null)
			File.WriteAllText(path, newText);

		release.SetResult();
		await reload;

		return await run;
	}

	[TestMethod]
	public async Task ACancellationBeforeTheFirstChange_LeavesEveryFileAndTheStep()
	{
		using var host = new TestHost();

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		await host.CloseAsync(host.First);
		await host.CloseAsync(host.Second);

		using var source = new CancellationTokenSource();

		await source.CancelAsync();

		UndoResult result = await host.Histories.UndoAsync(host.HistoryOf(host.First), source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
		Assert.AreEqual("-- b\n" + SecondText, File.ReadAllText(host.Second));
		Assert.IsTrue(host.HistoryOf(host.First).CanUndo);
	}

	// The close forgets the typing, whose step alone lay over the edit, so only the text can tell whether the edit is still the last change.
	[TestMethod]
	public async Task ACloseThatForgetsTyping_LeavesTheUndoOfTheEditToTheTextOfTheFile()
	{
		using var host = new TestHost();

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]),
			TestContext.CancellationToken
		);

		string edited = File.ReadAllText(host.First);
		string typed = edited + "typed after the edit";

		UndoHistory first = host.HistoryOf(host.First);
		UndoHistory second = host.HistoryOf(host.Second);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.First,
			view,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.TypeAsync(host.First, typed);
		first.Record(host.Histories.CreateTextEntry(first, "Typing", edited, typed));

		host.Coordinator.DetachView(view);
		await host.CloseAsync(host.First);

		Assert.AreEqual("Rename symbol", first.UndoSteps.Single().Description);

		UndoResult refused = await host.Histories.UndoAsync(second, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.Contains("'first.lua' changed after the edit.", refused.Message);
		Assert.AreEqual(typed, File.ReadAllText(host.First));

		File.WriteAllText(host.First, edited);

		UndoResult undone = await host.Histories.UndoAsync(second, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	// The edit saved the file, so its history has a step already as the first view opens.
	[TestMethod]
	public async Task AFileThatFirstOpensAfterTheEdit_IsAtItsSavedPoint_AndTheUndoLeavesIt()
	{
		using var host = new TestHost();

		await host.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		UndoHistory first = host.HistoryOf(host.First);
		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.First,
			view,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsFalse(IsDocumentDirty());
		Assert.IsFalse(first.IsDirty, "The file holds the edited text.");

		UndoResult undone = await host.Histories.UndoAsync(first, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsTrue(IsDocumentDirty(), "A view shows the document, so the undo leaves the save to the user.");
		Assert.IsTrue(first.IsDirty, "The file still holds the edited text.");

		bool IsDocumentDirty() => host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out DocumentSnapshot? snapshot) && snapshot.IsDirty;
	}

	// The views record the text of an open document, whose undo runs after the one of the files.
	[TestMethod]
	[DataRow(1)]
	[DataRow(3)]
	public async Task AChangeOfAnOpenDocumentWhileTheUndoDeletesFiles_BringsTheFilesBack(int typedAtDeletion)
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem: fileSystem);
		RecordingWindowView view = await OpenRecordingViewAsync(host, host.First);

		string folder = host.PathOf("made");
		string[] created = [.. Enumerable.Range(1, 3).Select(index => Path.Combine(folder, $"{index}.lua"))];

		await host.ApplyAsync(
			new WorkspaceEdit(
				[
					InsertInto(host.First, "-- a\n"),
					.. created.SelectMany(path => new WorkspaceChange[] { new CreateFile(TestDocumentUris.Of(path)), InsertInto(path, "-- b\n") }),
				]
			),
			TestContext.CancellationToken
		);

		Assert.AreEqual("-- a\n" + FirstText, view.Text);

		string files = host.ReadFiles();
		UndoHistory first = host.HistoryOf(host.First);
		ExecutionContext person = ExecutionContext.Capture()!;
		int deletions = 0;

		fileSystem.BeforeChange = () =>
		{
			if (++deletions == typedAtDeletion)
				ExecutionContext.Run(person, _ => view.Type("typed " + view.Text), null);
		};

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(created[0]), TestContext.CancellationToken);
		fileSystem.BeforeChange = null;

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome, refused.Message);
		Assert.AreEqual("'first.lua' changed in the meantime.", refused.Message?.Split(": ")[^1]);
		Assert.AreEqual(files, host.ReadFiles());
		Assert.AreEqual("typed -- a\n" + FirstText, view.Text);
		Assert.AreSequenceEqual(["Edit", "Rename symbol"], [.. first.UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(first, TestContext.CancellationToken)).Outcome);

		UndoResult undone = await host.Histories.UndoAsync(first, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(FirstText, view.Text);
		Assert.IsFalse(Directory.Exists(folder));
	}

	[TestMethod]
	public async Task AChangeOfAnOpenDocumentThatTheEditEmptied_BringsTheFilesBack()
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem: fileSystem);
		RecordingWindowView view = await OpenRecordingViewAsync(host, host.First);
		string created = host.PathOf("created.lua");

		await host.ApplyAsync(
			new WorkspaceEdit(
				[
					new CreateFile(TestDocumentUris.Of(host.First)) { Overwrite = true },
					new CreateFile(TestDocumentUris.Of(created)),
					InsertInto(created, "-- b\n"),
				]
			),
			TestContext.CancellationToken
		);

		ExecutionContext person = ExecutionContext.Capture()!;
		fileSystem.BeforeChange = () =>
		{
			fileSystem.BeforeChange = null;
			ExecutionContext.Run(person, _ => view.Type("typed"), null);
		};

		UndoResult refused = await host.Histories.UndoAsync(host.HistoryOf(created), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome, refused.Message);
		Assert.AreEqual("-- b\n", File.ReadAllText(created));
		Assert.HasCount(2, host.HistoryOf(host.First).UndoSteps);
	}

	// The edit moves a line out of an open document into a file, so a run that stops between the two would leave it in neither.
	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public async Task AFaultOrAKeyAtAnyMomentOfARun_LeavesTheMovedTextInOneOfItsPlaces(bool isRedo, bool isKey)
	{
		// Each round stops the run one moment later, until a run has fewer moments than that.
		for (int stopAt = 1; await StopRunAsync(isRedo, isKey, stopAt); stopAt++)
			Assert.IsLessThan(50, stopAt);
	}

	/// <summary>Stops an undo or a redo at one of its moments, and returns whether it had so many.</summary>
	private async Task<bool> StopRunAsync(bool isRedo, bool isKey, int stopAt)
	{
		ScriptedDocumentFileSystem fileSystem = new(new LocalDocumentFileSystem());
		using var host = new TestHost(fileSystem: fileSystem);

		int moment = 0;
		Action? stop = null;
		string created = host.PathOf("created.lua");
		File.WriteAllText(host.First, "moved\n" + FirstText);

		RecordingWindowView view = new("editor", new ScriptedUiDispatcher(action =>
		{
			if (isKey)
				stop?.Invoke();

			action();
			return Task.CompletedTask;
		}));

		_ = await host.Coordinator.OpenWithViewAsync(host.First, view, s_openOptions, TestContext.CancellationToken);
		view.Join(host.Histories);

		TextEdit cut = new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(1, 0)), string.Empty);

		await host.ApplyAsync(
			new WorkspaceEdit(
				[
					new TextDocumentEdit(TestDocumentUris.Of(host.First), [cut]),
					new CreateFile(TestDocumentUris.Of(created)),
					InsertInto(created, "moved\n"),
				]
			),
			TestContext.CancellationToken
		);

		UndoHistory history = host.HistoryOf(created);

		if (isRedo)
			Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);

		(string text, string files) = (view.Text, host.ReadFiles());
		ExecutionContext person = ExecutionContext.Capture()!;

		stop = fileSystem.BeforeChange = () =>
		{
			if (++moment != stopAt)
				return;

			if (!isKey)
				throw new IOException("The disk is full.");

			ExecutionContext.Run(person, _ => view.Type("typed " + view.Text), null);
		};

		UndoResult result = isRedo
			? await host.Histories.RedoAsync(history, TestContext.CancellationToken)
			: await host.Histories.UndoAsync(history, TestContext.CancellationToken);

		stop = fileSystem.BeforeChange = null;

		if (moment < stopAt)
			return false;

		string left = view.Text.Replace("typed ", string.Empty);
		string message = $"{stopAt}: {result.Outcome} {result.Message}";

		if (result.Outcome == UndoOutcome.Refused)
			Assert.AreEqual((text, files), (left, host.ReadFiles()), message);
		else
			Assert.AreEqual(UndoOutcome.Applied, result.Outcome, message);

		Assert.AreEqual(isKey, view.Text != left, message);
		Assert.AreNotEqual(left.Contains("moved"), File.Exists(created) && File.ReadAllText(created).Contains("moved"), message);

		return true;
	}

	[TestMethod]
	public async Task AnOpenDocumentWhosePartWasUndoneAlone_DoesNotKeepTheFiles()
	{
		using var host = new TestHost();
		RecordingWindowView view = await OpenRecordingViewAsync(host, host.First);
		string created = host.PathOf("created.lua");

		await host.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- a\n"), new CreateFile(TestDocumentUris.Of(created)), InsertInto(created, "-- b\n")]),
			TestContext.CancellationToken
		);

		UndoHistory first = host.HistoryOf(host.First);
		UndoResult alone = await first.UndoHereOnlyAsync(first.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, alone.Outcome, alone.Message);
		view.Type("typed");

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(created), TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsFalse(File.Exists(created));
		Assert.AreEqual("typed", view.Text);
	}

	private async Task<RecordingWindowView> OpenRecordingViewAsync(TestHost host, string path)
	{
		var dispatcher = new ScriptedUiDispatcher(action =>
		{
			action();
			return Task.CompletedTask;
		});

		var view = new RecordingWindowView("editor", dispatcher);

		_ = await host.Coordinator.OpenWithViewAsync(path, view, s_openOptions, TestContext.CancellationToken);
		view.Join(host.Histories);

		return view;
	}

	private sealed class TestHost : IDisposable
	{
		private readonly TemporaryFolder _directory = new();
		private readonly WorkspaceEditApplier _applier;

		internal TestHost(
			bool saveUnattachedDocuments = true,
			long maxKeptContentBytes = 1024 * 1024,
			IDocumentFileSystem? fileSystem = null,
			Func<string?>? resolveAuthor = null
		)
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

			Histories = new DocumentHistoryTracker(Coordinator);

			_applier = new WorkspaceEditApplier(
				Coordinator,

				new WorkspaceEditApplierOptions
				{
					OpenOptions = s_openOptions,
					SaveUnattachedDocuments = saveUnattachedDocuments,
					Histories = Histories,
					UndoDescription = "Rename symbol",
					MaxKeptContentBytes = maxKeptContentBytes,
					ResolveAuthor = resolveAuthor,
				}
			);
		}

		internal string First { get; }

		internal string Second { get; }

		internal DocumentStore Store { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal DocumentHistoryTracker Histories { get; }

		internal string PathOf(string name) => Path.Combine(_directory.Path, name);

		internal string ReadFiles() => string.Join(
			'\n',
			Directory
				.EnumerateFileSystemEntries(_directory.Path, "*", SearchOption.AllDirectories)
				.Order(StringComparer.Ordinal)
				.Select(path => File.Exists(path) ? $"{path}: {File.ReadAllText(path)}" : path)
		);

		internal UndoHistory HistoryOf(string path) => Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(path));

		internal Task<WorkspaceEditApplyResult> ApplyAsync(WorkspaceEdit edit, CancellationToken cancellationToken) =>
			_applier.ApplyAsync(edit, cancellationToken);

		// Renames the document of a file or saves it as another one, as a user does after the edit.
		internal async Task MoveAsync(string path, string newPath, bool isSaveAs)
		{
			DocumentSnapshot snapshot = (await Coordinator.OpenAsync(path, s_openOptions)).Snapshot!;

			bool moved = isSaveAs
				? (await Coordinator.SaveAsAsync(new DocumentSaveAsRequest(snapshot.Identity, snapshot.OnDiskStamp, newPath))).StoreResult.Outcome
					== DocumentSaveAsOutcome.SavedAs
				: (await Coordinator.RenameAsync(new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, newPath))).StoreResult.Outcome
					== DocumentRenameOutcome.Renamed;

			Assert.IsTrue(moved);
		}

		// Types into a document the store tracks and writes it, as a user who typed and saved does.
		internal async Task TypeAsync(string path, string text)
		{
			DocumentSnapshot snapshot = Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? tracked)
				? tracked
				: (await Coordinator.OpenAsync(path, s_openOptions)).Snapshot!;

			DocumentSnapshot replaced = Store.Replace(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)).Snapshot!;

			await Coordinator.SaveAsync(new DocumentSaveRequest(replaced.Identity, replaced.OnDiskStamp));
		}

		// Stops tracking a document, as closing its last tab does.
		internal async Task CloseAsync(string path)
		{
			if (Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot))
				await Coordinator.CloseAsync(new DocumentCloseRequest(snapshot.Identity));
		}

		public void Dispose()
		{
			Histories.Dispose();

			Coordinator.DisposeAsync().AsTask().GetAwaiter().GetResult();
			Store.DisposeAsync().AsTask().GetAwaiter().GetResult();

			_directory.Dispose();
		}
	}
}
