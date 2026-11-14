using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Undo;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers the undo of a workspace edit across files: renames, moves and created files included, and the refusal when a file moved on.
/// </summary>
[TestClass]
public sealed class WorkspaceEditHistoryTests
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
	public async Task UndoAsync_AnEditOverTwoFiles_RestoresBothInOneStep()
	{
		using var host = new TestHost();

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]), TestContext.CancellationToken);

		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
		Assert.IsTrue(host.History.CanUndo);

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.IsFalse(host.History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_ARenameFollowedByAnEditOfTheNewName_MovesTheFileBackAndRestoresItsText()
	{
		using var host = new TestHost();
		string renamed = host.PathOf("renamed.lua");

		await host.History.ApplyAsync(
			new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(renamed)), InsertInto(renamed, "-- moved\n")]),
			TestContext.CancellationToken
		);

		Assert.IsFalse(File.Exists(host.First));
		Assert.AreEqual("-- moved\n" + FirstText, File.ReadAllText(renamed));

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome, result.Failure?.Message);
		Assert.IsFalse(File.Exists(renamed));
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task UndoAsync_AnEditThenARename_RestoresTheTextAtTheOldNameAndMovesTheFileBack()
	{
		using var host = new TestHost();
		string renamed = host.PathOf("renamed.lua");

		await host.History.ApplyAsync(
			new WorkspaceEdit([InsertInto(host.First, "-- before the move\n"), new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(renamed))]),
			TestContext.CancellationToken
		);

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome, result.Failure?.Message);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.IsFalse(File.Exists(renamed));
	}

	[TestMethod]
	public async Task UndoAsync_ACreatedFileWithText_IsDeleted()
	{
		using var host = new TestHost();
		string created = host.PathOf("created.lua");

		await host.History.ApplyAsync(
			new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created)), InsertInto(created, "return 1")]),
			TestContext.CancellationToken
		);

		Assert.AreEqual("return 1", File.ReadAllText(created));

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome, result.Failure?.Message);
		Assert.IsFalse(File.Exists(created));
	}

	[TestMethod]
	public async Task UndoAsync_AFolderRename_MovesTheFolderBack()
	{
		using var host = new TestHost();

		string folder = host.PathOf("lib");
		string inside = Path.Combine(folder, "util.lua");

		Directory.CreateDirectory(folder);
		File.WriteAllText(inside, "return {}");

		string moved = host.PathOf("modules");

		await host.History.ApplyAsync(
			new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(folder), TestDocumentUris.Of(moved))]),
			TestContext.CancellationToken
		);

		Assert.IsTrue(File.Exists(Path.Combine(moved, "util.lua")));

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome, result.Failure?.Message);
		Assert.IsTrue(File.Exists(inside));
		Assert.IsFalse(Directory.Exists(moved));
	}

	[TestMethod]
	public async Task UndoAsync_AFileEditedSinceTheEdit_RefusesWithTheNameAndChangesNothing()
	{
		using var host = new TestHost();

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n"), InsertInto(host.Second, "-- b\n")]), TestContext.CancellationToken);

		// The user types into the second file after the edit.
		await host.TypeAsync(host.Second, "-- b\nand more");

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, result.Outcome);
		StringAssert.Contains(result.Reason, "second.lua");

		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
		Assert.IsTrue(host.History.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_AFileChangedOnDiskSinceTheEdit_Refuses()
	{
		using var host = new TestHost();

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		// Another program writes the file, and the store was not told, so the check reads the file when the tracked document is gone.
		await host.ReleaseAsync(host.First);
		File.WriteAllText(host.First, "written by another program");

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, result.Outcome);
		StringAssert.Contains(result.Reason, "first.lua");
		Assert.AreEqual("written by another program", File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task UndoAsync_ACreatedFileThatWasDeletedSinceTheEdit_Refuses()
	{
		using var host = new TestHost();
		string created = host.PathOf("created.lua");

		await host.History.ApplyAsync(new WorkspaceEdit([new CreateFile(TestDocumentUris.Of(created))]), TestContext.CancellationToken);

		await host.ReleaseAsync(created);
		File.Delete(created);

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, result.Outcome);
	}

	[TestMethod]
	public async Task UndoAsync_ARenamedFileThatMovedAgainSinceTheEdit_Refuses()
	{
		using var host = new TestHost();
		string renamed = host.PathOf("renamed.lua");

		await host.History.ApplyAsync(
			new WorkspaceEdit([new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(renamed))]),
			TestContext.CancellationToken
		);

		await host.ReleaseAsync(renamed);
		File.Move(renamed, host.PathOf("elsewhere.lua"));

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, result.Outcome);
		StringAssert.Contains(result.Reason, "renamed.lua");
		Assert.IsFalse(File.Exists(host.First));
	}

	[TestMethod]
	public async Task UndoAsync_ARefusedStep_IsAvailableAgainOnceTheFileIsAsTheEditLeftIt()
	{
		using var host = new TestHost();

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);
		await host.TypeAsync(host.First, "-- a\nextra");

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, (await host.History.UndoAsync(TestContext.CancellationToken)).Outcome);

		await host.TypeAsync(host.First, "-- a\n" + FirstText);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, (await host.History.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task UndoAsync_AnEditThatDeletedAFile_RefusesBecauseTheContentCannotComeBack()
	{
		using var host = new TestHost();

		await host.History.ApplyAsync(new WorkspaceEdit([new DeleteFile(TestDocumentUris.Of(host.Second))]), TestContext.CancellationToken);

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, result.Outcome);
		StringAssert.Contains(result.Reason, "deleted");
		Assert.IsFalse(File.Exists(host.Second));
	}

	[TestMethod]
	public async Task UndoAsync_AnEmptyHistory_HasNothingToUndo()
	{
		using var host = new TestHost();

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.NothingToUndo, result.Outcome);
		Assert.IsNull(host.History.UndoTitle);
	}

	[TestMethod]
	public async Task BeginStep_GroupsEveryEditOfTheScopeIntoOneUndo()
	{
		using var host = new TestHost();

		using (host.History.BeginStep("Rename everything"))
		{
			await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- 1\n")]), TestContext.CancellationToken);
			await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.Second, "-- 2\n")]), TestContext.CancellationToken);

			Assert.IsFalse(host.History.CanUndo, "The step joins the history when its scope ends.");
		}

		Assert.AreEqual("Rename everything", host.History.UndoTitle);

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.IsFalse(host.History.CanUndo);
	}

	[TestMethod]
	public async Task Apply_WithNoScope_MakesEachEditItsOwnStep()
	{
		using var host = new TestHost();

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- 1\n")]), TestContext.CancellationToken);
		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.Second, "-- 2\n")]), TestContext.CancellationToken);

		await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.AreEqual("-- 1\n" + FirstText, File.ReadAllText(host.First));
		Assert.IsTrue(host.History.CanUndo);
	}

	[TestMethod]
	public async Task BeginStep_AScopeThatChangedNothing_AddsNoStep()
	{
		using var host = new TestHost();

		using (host.History.BeginStep("Nothing"))
			await host.History.ApplyAsync(new WorkspaceEdit([]), TestContext.CancellationToken);

		Assert.IsFalse(host.History.CanUndo);
	}

	[TestMethod]
	public async Task MaxSteps_DropsTheOldestStep()
	{
		using var host = new TestHost(new WorkspaceEditHistoryOptions { MaxSteps = 2 });

		for (int index = 0; index < 3; index++)
			await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, $"-- {index}\n")]), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, (await host.History.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, (await host.History.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(WorkspaceEditUndoOutcome.NothingToUndo, (await host.History.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("-- 0\n" + FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task Changed_IsRaisedWhenAStepJoinsAndWhenAnUndoTakesItOut()
	{
		using var host = new TestHost();

		int raised = 0;
		host.History.Changed += (_, _) => raised++;

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		Assert.AreEqual(1, raised);

		await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public async Task UndoAsync_ADocumentThatAViewShows_UpdatesTheViewAndKeepsTheFileUnsavedLikeTheEdit()
	{
		using var host = new TestHost(applierOptions: new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		var view = new FakePublishingView("editor");
		await host.Coordinator.OpenWithViewAsync(filePath: host.First, options: s_openOptions, view, cancellationToken: TestContext.CancellationToken);

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		Assert.AreEqual("-- a\n" + FirstText, view.Text);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Undone, result.Outcome);
		Assert.AreEqual(FirstText, view.Text);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task UndoAsync_AViewThatTypedSinceTheEdit_Refuses()
	{
		using var host = new TestHost(applierOptions: new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		var view = new FakePublishingView("editor");
		await host.Coordinator.OpenWithViewAsync(filePath: host.First, options: s_openOptions, view, cancellationToken: TestContext.CancellationToken);

		await host.History.ApplyAsync(new WorkspaceEdit([InsertInto(host.First, "-- a\n")]), TestContext.CancellationToken);

		view.Type(view.Text + "typed after the edit");

		WorkspaceEditUndoResult result = await host.History.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditUndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("-- a\n" + FirstText + "typed after the edit", view.Text);
	}

	private sealed class TestHost : IDisposable
	{
		private readonly TemporaryDirectory _directory = new();

		internal TestHost(WorkspaceEditHistoryOptions? options = null, WorkspaceEditApplierOptions? applierOptions = null)
		{
			First = PathOf("first.lua");
			Second = PathOf("second.lua");

			File.WriteAllText(First, FirstText);
			File.WriteAllText(Second, SecondText);

			Store = new DocumentStore(new LocalDocumentFileSystem());

			Coordinator = new DocumentViewCoordinator(
				Store,

				new ScriptedUiDispatcher(action =>
				{
					action();
					return Task.CompletedTask;
				})
			);

			History = new WorkspaceEditHistory(
				Coordinator,
				applierOptions ?? new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, CommitsUnattachedDocuments = true },
				options
			);
		}

		internal string First { get; }

		internal string Second { get; }

		internal DocumentStore Store { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal WorkspaceEditHistory History { get; }

		internal string PathOf(string name) => Path.Combine(_directory.Path, name);

		// Types into a document the store tracks and writes it, as a user who typed and saved does.
		internal async Task TypeAsync(string path, string text)
		{
			DocumentSnapshot snapshot = Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? tracked)
				? tracked
				: (await Coordinator.OpenAsync(path, s_openOptions)).Snapshot!;

			DocumentSnapshot replaced = Store.Replace(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)).Snapshot!;

			await Coordinator.CommitAsync(new DocumentCommitRequest(replaced.Identity, replaced.OnDiskStamp));
		}

		// Stops tracking a document, as closing its last tab does.
		internal async Task ReleaseAsync(string path)
		{
			if (Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot))
				await Coordinator.ReleaseAsync(new DocumentReleaseRequest(snapshot.Identity));
		}

		public void Dispose()
		{
			Coordinator.DisposeAsync().AsTask().GetAwaiter().GetResult();
			Store.DisposeAsync().AsTask().GetAwaiter().GetResult();

			_directory.Dispose();
		}
	}
}
