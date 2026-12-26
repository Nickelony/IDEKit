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
/// Covers what happens while a workspace edit or its undo runs over several files: a tab that opens or closes, typing, an
/// undo and another edit.
/// </summary>
[TestClass]
public sealed class WorkspaceEditMeanwhileTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(true, true)]
	[DataRow(false, false)]
	[DataRow(false, true)]
	public async Task AFileThatOpensInATab_WhileAnEditWritesTheFiles_HasTheStepsOfBothEdits(bool isSavedAlready, bool isTypedIn)
	{
		await using var host = new TestHost();
		RecordingWindowView? view = null;

		await host.ApplyAsync(host.Insert("earlier ", host.First, host.Second));

		// The edit saves the first file before the second one.
		host.OnceBeforeTheWriteOf(
			isSavedAlready ? host.Second : host.First,
			async () =>
			{
				view = await host.OpenAsync(host.First);

				if (isTypedIn)
					view.Type("typed " + view.Text);
			}
		);

		await host.ApplyAsync(host.Insert("later ", host.First, host.Second));

		UndoHistory first = host.HistoryOf(host.First);

		Assert.IsNull(first.BarrierDescription);
		Assert.AreSequenceEqual(isTypedIn ? ["Edit", "later", "earlier"] : ["later", "earlier"], [.. first.UndoSteps.Select(step => step.Description)]);

		if (isTypedIn)
			await host.UndoAsync(host.First);

		Assert.AreEqual("later earlier first", view!.Text);
		Assert.AreEqual("later earlier first", File.ReadAllText(host.First));

		await host.UndoAsync(host.First);

		Assert.AreEqual("earlier first", view.Text);
		Assert.AreEqual("earlier second", File.ReadAllText(host.Second));

		// The person saves the text of an open file, so the undo leaves the later text in it.
		Assert.AreEqual("later earlier first", File.ReadAllText(host.First));
		Assert.IsTrue(first.IsDirty, "The history says that the file holds a text which it does not hold.");

		await host.UndoAsync(host.First);

		Assert.AreEqual("first", view.Text);
		Assert.AreEqual("second", File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ATabThatClosesWhileAnEditWritesTheFiles_LeavesOneStepThatIsUndone()
	{
		await using var host = new TestHost();
		RecordingWindowView view = await host.OpenAsync(host.First);

		await host.ApplyAsync(host.Insert("earlier ", host.Second));

		// The edit saves the second file first, and then the document that no view shows any more.
		host.OnceBeforeTheWriteOf(
			host.Second,
			() =>
			{
				host.Close(view);
				return Task.CompletedTask;
			}
		);

		await host.ApplyAsync(host.Insert("later ", host.Second, host.First));
		await host.ForgetAsync(host.First);

		Assert.AreEqual("later first", File.ReadAllText(host.First));

		await host.UndoAsync(host.First);

		Assert.AreEqual("first", File.ReadAllText(host.First));
		Assert.AreEqual("earlier second", File.ReadAllText(host.Second));

		await host.UndoAsync(host.Second);

		Assert.AreEqual("second", File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task AFileThatOpensBetweenTwoChangesOfTheEdit_IsUndoneThroughBoth()
	{
		await using var host = new TestHost();
		RecordingWindowView? view = null;
		string created = host.PathOf("created.txt");

		host.OnceBeforeTheWriteOf(created, async () => view = await host.OpenAsync(host.First));

		await host.ApplyAsync(
			new WorkspaceEdit(
				[
					TestHost.InsertInto(host.First, "one "),
					new CreateFile(DocumentUri.FromLocalPath(created)),
					TestHost.InsertInto(host.First, "two "),
				]
			)
		);

		Assert.AreEqual("two one first", view!.Text);

		await host.UndoAsync(host.First);

		Assert.AreEqual("first", view.Text);
		Assert.IsFalse(File.Exists(created));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(host.HistoryOf(host.First), TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("two one first", view.Text);
		Assert.IsTrue(File.Exists(created));
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AFileThatOpensWhileAnUndoOrARedoWritesIt_KeepsItsSteps(bool isRedo)
	{
		await using var host = new TestHost();

		await host.ApplyAsync(host.Insert("earlier ", host.First, host.Second));
		await host.ApplyAsync(host.Insert("later ", host.First, host.Second));

		if (isRedo)
			await host.UndoAsync(host.First);

		RecordingWindowView? view = null;
		host.OnceBeforeTheWriteOf(host.First, async () => view = await host.OpenAsync(host.First));

		UndoHistory first = host.HistoryOf(host.First);
		UndoResult result = isRedo
			? await host.Histories.RedoAsync(first, TestContext.CancellationToken)
			: await host.Histories.UndoAsync(first, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.IsNull(first.BarrierDescription);
		Assert.AreEqual(isRedo ? "later earlier first" : "earlier first", view!.Text);

		await host.UndoAsync(host.First);

		Assert.AreEqual(isRedo ? "earlier first" : "first", view.Text);
	}

	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public async Task AnEditThatComesWhileAnUndoOrARedoChangesItsFiles_IsRefusedAndChangesNothing(bool isRedo, bool hasFileOperations)
	{
		await using var host = new TestHost();
		string moved = host.PathOf("moved.txt");

		await host.ApplyAsync(host.Insert("earlier ", host.First, host.Second));

		if (isRedo)
			await host.UndoAsync(host.First);

		WorkspaceEdit late = hasFileOperations
			? new WorkspaceEdit([new RenameFile(DocumentUri.FromLocalPath(host.Second), DocumentUri.FromLocalPath(moved)), TestHost.InsertInto(moved, "late ")])
			: host.Insert("late ", host.PathOf("third.txt"), host.Second);

		WorkspaceEditApplyResult? refused = null;

		host.OnceBeforeTheWriteOf(host.First, async () => refused = await host.Applier("late").ApplyAsync(late));

		UndoHistory first = host.HistoryOf(host.First);
		UndoResult result = isRedo
			? await host.Histories.RedoAsync(first, TestContext.CancellationToken)
			: await host.Histories.UndoAsync(first, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.AreEqual(isRedo ? "earlier first" : "first", File.ReadAllText(host.First));
		Assert.AreEqual(isRedo ? "earlier second" : "second", File.ReadAllText(host.Second));
		Assert.AreEqual("third", File.ReadAllText(host.PathOf("third.txt")));
		Assert.IsFalse(File.Exists(moved));

		Assert.AreEqual(WorkspaceEditApplyOutcome.PlanRefused, refused!.Outcome);
		Assert.AreSequenceEqual(
			[new WorkspaceEditPlanIssue(DocumentUri.FromLocalPath(host.Second), WorkspaceEditPlanIssueKind.ChangeInProgress)],
			refused.Plan.Issues
		);
		Assert.AreEqual((isRedo, !isRedo), (first.CanUndo, first.CanRedo), "The refused edit leaves no step.");

		await host.ApplyAsync(late);
		await host.UndoAsync(hasFileOperations ? moved : host.Second);

		Assert.AreEqual(isRedo ? "earlier second" : "second", File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task AnUndoAndAnEditThatComeWhileAnEditRuns_AreRefused()
	{
		await using var host = new TestHost();

		await host.ApplyAsync(host.Insert("earlier ", host.First, host.Second));

		UndoResult? undone = null;
		WorkspaceEditApplyResult? late = null;

		// The edit writes the first file, and the second one is only named by it so far.
		host.OnceBeforeTheWriteOf(
			host.First,
			async () =>
			{
				undone = await host.Histories.UndoAsync(host.HistoryOf(host.Second));
				late = await host.Applier("late").ApplyAsync(host.Insert("late ", host.Second));
			}
		);

		await host.ApplyAsync(host.Insert("later ", host.First, host.Second));

		Assert.AreEqual(UndoOutcome.Refused, undone!.Outcome);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.ChangeInProgress, late!.Plan.Issues.Single().Kind);
		Assert.AreEqual("later earlier second", File.ReadAllText(host.Second));

		await host.UndoAsync(host.First);
		await host.UndoAsync(host.First);

		Assert.AreEqual("first", File.ReadAllText(host.First));
		Assert.AreEqual("second", File.ReadAllText(host.Second));
	}

	// The view of a host that records nothing shows the file, whose emptying the edit saves before it has a step for it.
	[TestMethod]
	public async Task AShownFileThatTheEditEmptied_IsNoSavedFileAfterTheUndo()
	{
		await using var host = new TestHost();
		RecordingWindowView view = await host.OpenAsync(host.First, isRecording: false);

		await host.ApplyAsync(new WorkspaceEdit([new CreateFile(DocumentUri.FromLocalPath(host.First)) { Overwrite = true }]));

		Assert.IsFalse(host.HistoryOf(host.First).IsDirty);

		await host.UndoAsync(host.First);

		Assert.AreEqual("first", view.Text);
		Assert.IsEmpty(File.ReadAllText(host.First));
		Assert.IsTrue(host.HistoryOf(host.First).IsDirty);
	}

	private sealed class TestHost : IAsyncDisposable
	{
		private readonly TemporaryFolder _directory = new();
		private readonly ScriptedDocumentFileSystem _fileSystem = new(new LocalDocumentFileSystem());
		private readonly DocumentStore _store;
		private readonly DocumentViewCoordinator _coordinator;

		// What the person and the agents do comes from no flow of an edit or an undo.
		private readonly ExecutionContext _person = ExecutionContext.Capture()!;

		private readonly ScriptedUiDispatcher _dispatcher = new(action =>
		{
			action();
			return Task.CompletedTask;
		});

		internal TestHost()
		{
			First = PathOf("first.txt");
			Second = PathOf("second.txt");

			foreach (string name in new[] { "first", "second", "third" })
				File.WriteAllText(PathOf(name + ".txt"), name);

			_store = new DocumentStore(_fileSystem);
			_coordinator = new DocumentViewCoordinator(_store, _dispatcher);
			Histories = new DocumentHistoryTracker(_coordinator);
		}

		internal string First { get; }

		internal string Second { get; }

		internal DocumentHistoryTracker Histories { get; }

		internal static TextDocumentEdit InsertInto(string path, string text) =>
			new(DocumentUri.FromLocalPath(path), [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), text)]);

		internal string PathOf(string name) => Path.Combine(_directory.Path, name);

		internal UndoHistory HistoryOf(string path) => Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(path));

		internal WorkspaceEdit Insert(string text, params string[] paths) => new([.. paths.Select(path => InsertInto(path, text))]);

		internal WorkspaceEditApplier Applier(string description)
		{
			return new WorkspaceEditApplier(
				_coordinator,
				new WorkspaceEditApplierOptions
				{
					OpenOptions = s_openOptions,
					SaveUnattachedDocuments = true,
					CloseSavedOpenedDocuments = true,
					Histories = Histories,
					UndoDescription = description,
				}
			);
		}

		internal async Task ApplyAsync(WorkspaceEdit edit)
		{
			string description = edit.DocumentEdits is [{ TextEdits: [{ } inserted, ..] }, ..] ? inserted.NewText.Trim() : "edit";
			WorkspaceEditApplyResult applied = await Applier(description).ApplyAsync(edit);

			Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, applied.Outcome, applied.Failure?.Message);
		}

		internal async Task UndoAsync(string path)
		{
			UndoResult undone = await Histories.UndoAsync(HistoryOf(path));
			Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		}

		internal async Task<RecordingWindowView> OpenAsync(string path, bool isRecording = true)
		{
			var view = new RecordingWindowView(path, _dispatcher);

			_ = await _coordinator.OpenWithViewAsync(path, view, s_openOptions);

			if (isRecording)
				view.Join(Histories);

			return view;
		}

		internal void Close(RecordingWindowView view)
		{
			view.Leave();
			_coordinator.DetachView(view);
		}

		/// <summary>Stops tracking a document, as a host does once no tab shows it.</summary>
		internal async Task ForgetAsync(string path)
		{
			if (_store.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot))
				await _coordinator.CloseAsync(new DocumentCloseRequest(snapshot.Identity));
		}

		/// <summary>Runs an action of somebody else right before the next write of a file.</summary>
		internal void OnceBeforeTheWriteOf(string path, Func<Task> actAsync)
		{
			_fileSystem.BeforeWrite = async written =>
			{
				if (written != path)
					return;

				_fileSystem.BeforeWrite = null;
				Task acting = Task.CompletedTask;
				ExecutionContext.Run(_person, _ => acting = actAsync(), null);

				await acting;
			};
		}

		public async ValueTask DisposeAsync()
		{
			Histories.Dispose();

			await _coordinator.DisposeAsync();
			await _store.DisposeAsync();

			_directory.Dispose();
		}
	}
}
