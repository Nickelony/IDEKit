using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;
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

	// The view holds the key back when the text of the edit comes, and takes the edit in with the typing that it publishes next.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AKeyThatLandsRightBeforeTheTextReachesTheWindow_LeavesOneStepForTheEdit(bool isOverlapping)
	{
		await using var host = new TestHost();
		File.WriteAllText(host.First, "a\nb\nc\nlast");

		RecordingWindowView view = null!;
		bool isTyped = true;
		bool isElsewhere = false;

		ScriptedUiDispatcher window = null!;
		window = new ScriptedUiDispatcher(action =>
		{
			window.HasAccess = true;

			if (!isTyped && host.IsChangedBy("later "))
			{
				isTyped = true;
				host.RunAsPerson(() => view.Type(TypedText()));
			}

			action();
			window.HasAccess = !isElsewhere;

			return Task.CompletedTask;
		});

		view = await host.OpenAsync(host.First, window: window);
		string start = view.Text;
		string text = TypedText();
		isTyped = false;

		// The calls of the edit reach the window one by one, so the key lands between two of them.
		isElsewhere = true;
		window.HasAccess = false;
		await host.ApplyAsync(host.Insert("later ", host.First, host.Second));
		isElsewhere = false;
		window.HasAccess = true;

		Assert.AreEqual(text, view.Text);
		await host.Histories.PublishAsync(host.HistoryOf(host.First));
		Assert.AreEqual(isOverlapping, view.HasConflict);

		if (isOverlapping)
			view.TakeStoreText();

		Assert.AreEqual("later " + (isOverlapping ? start : text), view.Text);

		while (host.HistoryOf(host.First).CanUndo)
			await host.UndoAsync(host.First);

		Assert.AreEqual(start, view.Text);
		await host.UndoAsync(host.Second);
		Assert.AreEqual("second", File.ReadAllText(host.Second));

		string TypedText() => isOverlapping ? "typed a\nb\nc\nlast" : "a\nb\nc\nlast typed";
	}

	[TestMethod]
	[DataRow("create")]
	[DataRow("rename target")]
	[DataRow("rename source")]
	[DataRow("delete")]
	public async Task AFileOperationOnAFileThatAnotherAuthorHolds_IsRefusedAndChangesNothing(string operation)
	{
		await using var host = new TestHost();
		await host.ApplyAsync(host.Insert("earlier ", host.First));

		var first = DocumentUri.FromLocalPath(host.First);
		var second = DocumentUri.FromLocalPath(host.Second);

		WorkspaceChange change = operation switch
		{
			"create" => new CreateFile(first) { Overwrite = true },
			"rename target" => new RenameFile(second, first) { Overwrite = true },
			"rename source" => new RenameFile(first, DocumentUri.FromLocalPath(host.PathOf("new.txt"))),
			_ => new DeleteFile(first),
		};

		UndoGroup? held = null;
		host.RunAsPerson(() => host.HistoryOf(host.First).TryBeginGroup("other", UndoPlaces.Everything, out held, out _, "agent"));
		WorkspaceEditApplyResult applied = await host.Applier("edit").ApplyAsync(new WorkspaceEdit([change]));

		Assert.AreEqual(WorkspaceEditApplyOutcome.PlanRefused, applied.Outcome);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.ChangeInProgress, applied.Plan.Issues.Single().Kind);
		Assert.AreEqual("earlier first", File.ReadAllText(host.First));

		held!.Dispose();
		await host.ApplyAsync(new WorkspaceEdit([change]));
	}

	[TestMethod]
	[DataRow("undo", "earlier first")]
	[DataRow("redo", "later earlier first")]
	[DataRow("create", "")]
	public async Task ATabThatOpensAfterAClosedFileWasWritten_KeepsTheStepsOfTheFile(string change, string text)
	{
		await using var host = new TestHost();
		await host.ApplyAsync(host.Insert("earlier ", host.First));

		if (change == "create")
		{
			await host.ApplyAsync(new WorkspaceEdit([new CreateFile(DocumentUri.FromLocalPath(host.First)) { Overwrite = true }]));
		}
		else
		{
			await host.ApplyAsync(host.Insert("later ", host.First));
			await host.UndoAsync(host.First);
		}

		if (change == "redo")
			Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(host.HistoryOf(host.First))).Outcome);

		RecordingWindowView view = await host.OpenAsync(host.First);

		Assert.AreEqual(text, view.Text);
		Assert.IsNull(host.HistoryOf(host.First).BarrierDescription);

		while (host.HistoryOf(host.First).CanUndo)
			await host.UndoAsync(host.First);

		Assert.AreEqual("first", view.Text);
	}

	// The person goes back to before the file while the change of another edit is raised, so that edit raises the close that the undo made.
	[TestMethod]
	public async Task AnUndoThatDeletesAnOpenFile_WhoseCloseAnotherEditRaises_KeepsTheTypingForTheRedo()
	{
		await using var host = new TestHost();
		string created = host.PathOf("created.txt");
		_ = await host.OpenAsync(host.First);

		await host.ApplyAsync(new WorkspaceEdit([new CreateFile(DocumentUri.FromLocalPath(created)), TestHost.InsertInto(created, "made")]));
		RecordingWindowView view = await host.OpenAsync(created);
		view.Type("made and typed");
		UndoHistory history = host.HistoryOf(created);
		await host.UndoAsync(created);

		host.OnceInAChangeOf(host.First, () => host.UndoAsync(created));
		await host.ApplyAsync(host.Insert("later ", host.First));

		Assert.IsFalse(File.Exists(created));
		view.Leave();

		while (history.CanRedo)
			Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(history)).Outcome);

		Assert.AreEqual("made and typed", File.ReadAllText(created));
	}

	[TestMethod]
	public async Task ATabThatOpensWhileAnUndoOfAnotherFileRaisesTheOpen_StartsAtItsSavedPoint()
	{
		await using var host = new TestHost();
		await host.ApplyAsync(host.Insert("earlier ", host.First));

		RecordingWindowView other = await host.OpenAsync(host.Second);
		await host.ApplyAsync(host.Insert("later ", host.Second));

		host.OnceInAChangeOf(host.Second, () => host.OpenAsync(host.First));
		await host.UndoAsync(host.Second);

		Assert.AreEqual("second", other.Text);
		Assert.IsFalse(host.HistoryOf(host.First).IsDirty, "The history says that the file does not hold the text which it holds.");
	}

	// The view opens with the text before the edit and learns of the edit once it is there.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AFileThatChangesWhileATabOpensIt_KeepsItsSteps(bool isUndo)
	{
		await using var host = new TestHost();
		await host.ApplyAsync(host.Insert("earlier ", host.First, host.Second));
		await host.ApplyAsync(host.Insert("later ", host.First, host.Second));

		await host.OpenWhileAsync(host.First, () => isUndo ? host.UndoAsync(host.Second) : host.ApplyAsync(host.Insert("latest ", host.First, host.Second)));

		UndoHistory first = host.HistoryOf(host.First);
		string[] steps = isUndo ? ["earlier"] : ["latest", "later", "earlier"];

		Assert.IsNull(first.BarrierDescription);
		Assert.AreSequenceEqual(steps, [.. first.UndoSteps.Select(step => step.Description)]);

		while (first.CanUndo)
			await host.UndoAsync(host.First);

		Assert.AreEqual("first", host.TextOf(host.First));
		Assert.AreEqual("second", File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task AFileThatAnotherProgramChangedWhileItWasClosed_EndsItsHistoryAlsoWhenAnotherFileChangesWhileItsTabOpens()
	{
		await using var host = new TestHost();
		await host.ApplyAsync(host.Insert("earlier ", host.First));
		File.WriteAllText(host.First, "outside");

		await host.OpenWhileAsync(host.First, () => host.ApplyAsync(host.Insert("later ", host.Second)));

		Assert.AreEqual("the file changed while it was closed", host.HistoryOf(host.First).BarrierDescription);
	}

	[TestMethod]
	public async Task AFileThatAnotherProgramAndThenAnEditChanged_WhileATabOpensIt_KeepsTheTextOfTheProgram()
	{
		await using var host = new TestHost();
		await host.ApplyAsync(host.Insert("earlier ", host.First));
		File.WriteAllText(host.First, "outside");

		await host.OpenWhileAsync(host.First, () => host.ApplyAsync(host.Insert("later ", host.First)));
		await host.UndoAsync(host.First);

		Assert.AreEqual("outside", host.TextOf(host.First));

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.First));

		Assert.AreNotEqual(UndoOutcome.Applied, undone.Outcome);
		Assert.AreEqual("outside", host.TextOf(host.First));
	}

	[TestMethod]
	public async Task AnUntitledDocumentWithoutARecorder_EndsItsHistoryAndTheUndoSaysWhatStays()
	{
		await using var host = new TestHost();
		DocumentUri untitled = host.CreateUntitled("text");
		UndoHistory history = host.Histories.GetOrCreateHistory(untitled);
		history.Record(host.Histories.CreateTextEntry(history, "typed", beforeText: string.Empty, afterText: "text"));

		TextEdit inserted = TestHost.InsertInto(host.First, "later ").TextEdits[0];
		await host.ApplyAsync(new WorkspaceEdit([TestHost.InsertInto(host.First, "later "), new TextDocumentEdit(untitled, [inserted])]));

		Assert.IsFalse(history.CanUndo, "The steps below the change would write over it.");
		Assert.AreEqual("a change of a document that is no file", history.BarrierDescription);

		UndoResult undone = await host.Histories.UndoAsync(host.HistoryOf(host.First));

		Assert.AreEqual(UndoOutcome.Incomplete, undone.Outcome, undone.Message);
		Assert.Contains("a change of a document that is no file", undone.Message);
		Assert.AreEqual("first", File.ReadAllText(host.First));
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

		internal DocumentUri CreateUntitled(string text) => _store.CreateUntitled(text, s_openOptions).Snapshot!.DocumentUri;

		internal async Task<RecordingWindowView> OpenAsync(string path, bool isRecording = true, IUiDispatcher? window = null)
		{
			var view = new RecordingWindowView(path, window ?? _dispatcher);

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

		internal bool IsChangedBy(string text) =>
			_store.TryGetSnapshot(DocumentUri.FromLocalPath(First), out DocumentSnapshot? snapshot) && snapshot.Content.StartsWith(text, StringComparison.Ordinal);

		internal void RunAsPerson(Action act) => ExecutionContext.Run(_person, _ => act(), null);

		internal string? TextOf(string path) =>
			_store.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot) ? snapshot.Content : null;

		/// <summary>Opens a tab, and runs an action of somebody else while the view opens the document.</summary>
		internal async Task OpenWhileAsync(string path, Func<Task> actAsync)
		{
			GatedDocumentView view = new GatedDocumentView(path).GateOn(nameof(IDocumentView.OpenAsync));
			Task<DocumentViewCoordinatorOpenResult> opening = _coordinator.OpenWithViewAsync(path, view, s_openOptions);

			await view.StartedAsync(nameof(IDocumentView.OpenAsync));
			await actAsync();
			view.Resume(nameof(IDocumentView.OpenAsync));

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, (await opening).Outcome);
		}

		/// <summary>Runs an action of the person while the next change of a file is raised, which ends before the raise goes on.</summary>
		internal void OnceInAChangeOf(string path, Func<Task> actAsync)
		{
			_coordinator.AttachedDocumentChanged += Act;

			void Act(object? sender, AttachedDocumentChangedEventArgs e)
			{
				if (e.Snapshot.DocumentUri.LocalPath != path)
					return;

				_coordinator.AttachedDocumentChanged -= Act;
				RunAsPerson(() => actAsync().GetAwaiter().GetResult());
			}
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
