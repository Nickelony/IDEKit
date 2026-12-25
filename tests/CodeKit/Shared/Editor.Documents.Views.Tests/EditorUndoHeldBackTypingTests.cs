using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;
#if AVALONIA

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers whose step the typing is that a view holds back, whoever publishes it and whatever group is open then.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorUndoHeldBackTypingTests
{
	// A host names the author by a value that it changes, or by one that flows with the call.
	private readonly AsyncLocal<string?> _caller = new();
	private string? _current;

	public required TestContext TestContext { get; set; }

	private EditorUndoRecorderOptions Options(bool isFlowing) => new()
	{
		TypingMergeWindow = TimeSpan.Zero,
		ResolveAuthor = () => isFlowing ? _caller.Value : _current,
	};

	private void Become(string? author)
	{
		_caller.Value = author;
		_current = author;
	}

	private static string[] Steps(UndoHistory history) =>
		[.. history.UndoSteps.Select(step => $"{step.Description} by {string.Join("+", step.Authors)}")];

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task AnUndoOfSomeoneElse_LeavesTheTypingToWhoeverTypedIt(bool isFlowing)
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(Options(isFlowing), uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(Options(isFlowing), uri);

		Become("ada");
		second.Editor.Document.Insert(3, " two");

		Become("agent");
		await host.Histories.PublishAsync(first.History, TestContext.CancellationToken);

		UndoResult ofAgent = await first.History.ForAuthor("agent").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NothingToApply, ofAgent.Outcome, ofAgent.Message);
		Assert.AreSequenceEqual(["Edit by ada"], Steps(first.History));

		UndoResult ofAda = await first.History.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, ofAda.Outcome, ofAda.Message);
		Assert.AreEqual(("one", "one"), (first.Editor.Text, second.Editor.Text));
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("agent")]
	public async Task AWorkspaceEdit_DoesNotTakeTheTypingBeforeItIntoItsStep(string? editor)
	{
		using var directory = new TemporaryFolder("undo-held-back-");

		string path = Path.Combine(directory.Path, "a.txt");
		string otherPath = Path.Combine(directory.Path, "b.txt");

		File.WriteAllText(path, "one");
		File.WriteAllText(otherPath, "uno");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane first = await host.OpenFileAsync(path, Options(isFlowing: true));
		EditorUndoTestHost.Pane second = await host.OpenFileAsync(path, Options(isFlowing: true));

		second.Editor.Document.Insert(3, " two");
		Become(editor);

		var applier = new WorkspaceEditApplier(
			host.Coordinator,

			new WorkspaceEditApplierOptions
			{
				OpenOptions = DocumentOpenOptions.Default,
				SaveUnattachedDocuments = true,
				Histories = host.Histories,
				UndoDescription = "Rename symbol",
				ResolveAuthor = () => _caller.Value,
			}
		);

		WorkspaceEditApplyResult applied = await applier.ApplyAsync(
			new WorkspaceEdit([InsertAtStart(path), InsertAtStart(otherPath)]),
			TestContext.CancellationToken
		);

		Assert.IsTrue(applied.Succeeded);
		Assert.AreSequenceEqual([$"Rename symbol by {editor}", "Edit by "], Steps(first.History));

		UndoResult undone = await first.History.ForAuthor(editor).UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(("one two", "uno"), (first.Editor.Text, File.ReadAllText(otherPath)));
	}

	[TestMethod]
	public async Task AnUndoFromAnotherFile_LeavesTheTypingThatItPublishesAStep()
	{
		using var directory = new TemporaryFolder("undo-held-back-");

		string path = Path.Combine(directory.Path, "a.txt");
		string otherPath = Path.Combine(directory.Path, "b.txt");

		File.WriteAllText(path, "one");
		File.WriteAllText(otherPath, "uno");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane first = await host.OpenFileAsync(path, Options(isFlowing: true));
		EditorUndoTestHost.Pane second = await host.OpenFileAsync(path, Options(isFlowing: true));

		var applier = new WorkspaceEditApplier(
			host.Coordinator,

			new WorkspaceEditApplierOptions
			{
				OpenOptions = DocumentOpenOptions.Default,
				SaveUnattachedDocuments = true,
				Histories = host.Histories,
				UndoDescription = "Rename symbol",
			}
		);

		_ = await applier.ApplyAsync(new WorkspaceEdit([InsertAtStart(path), InsertAtStart(otherPath)]), TestContext.CancellationToken);
		second.Editor.Document.Insert(second.Editor.Document.TextLength, " two");

		UndoHistory other = host.Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(otherPath));
		UndoResult refused = await other.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome, refused.Message);
		Assert.AreSequenceEqual(["Edit by ", "Rename symbol by "], Steps(first.History));

		Assert.AreEqual(UndoOutcome.Applied, (await first.History.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(("-- one", "-- one"), (first.Editor.Text, second.Editor.Text));

		Assert.AreEqual(UndoOutcome.Applied, (await other.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(("one", "uno"), (first.Editor.Text, File.ReadAllText(otherPath)));
	}

	[TestMethod]
	public async Task ACommandThatPublishesInItsOwnGroup_LeavesTheTypingItsOwnStep()
	{
		using var directory = new TemporaryFolder("undo-held-back-");

		string path = Path.Combine(directory.Path, "a.txt");
		File.WriteAllText(path, "one");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane first = await host.OpenFileAsync(path, Options(isFlowing: true));
		EditorUndoTestHost.Pane second = await host.OpenFileAsync(path, Options(isFlowing: true));

		second.Editor.Document.Insert(3, " two");

		using (host.Histories.UndoTracker.BeginGroup("Save and stamp"))
		{
			await host.SaveAsync(second);
			first.Editor.Document.Insert(0, "// ");
		}

		Assert.AreSequenceEqual(["Save and stamp by ", "Edit by "], Steps(first.History));
	}

	[TestMethod]
	public async Task ACommandThatEditsAHeldBackText_TakesItsOwnChangeOnly()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(Options(isFlowing: true), uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(Options(isFlowing: true), uri);

		second.Editor.Document.Insert(3, " two");

		using (host.Histories.UndoTracker.BeginGroup("Comment out"))
		{
			second.Editor.Document.Insert(0, "// ");
			await host.Histories.PublishAsync(first.History, TestContext.CancellationToken);
		}

		Assert.AreSequenceEqual(["Comment out by ", "Edit by "], Steps(first.History));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(first.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(("one two", "one two"), (first.Editor.Text, second.Editor.Text));
	}

	// The typing reaches the history while the group is open and has a change already, so its step lies below or above the one of the group.
	[TestMethod]
	public async Task TypingThatIsPublishedInTheMiddleOfAGroup_CanBeUndoneWithTheGroup()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one\n\n\n\n");

		EditorUndoTestHost.Pane first = await host.OpenAsync(Options(isFlowing: true), uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(Options(isFlowing: true), uri);

		second.Editor.Document.Insert(second.Editor.Document.TextLength, "end");

		using (host.Histories.UndoTracker.BeginGroup("Comment out"))
		{
			first.Editor.Document.Insert(0, "// ");
			await host.Histories.PublishAsync(first.History, TestContext.CancellationToken);
		}

		Assert.AreEqual("// one\n\n\n\nend", first.Editor.Text);
		Assert.AreEqual(first.Editor.Text, second.Editor.Text);
		Assert.HasCount(2, first.History.UndoSteps);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(first.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(first.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(("one\n\n\n\n", "one\n\n\n\n"), (first.Editor.Text, second.Editor.Text));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task TwoViewsThatBothHoldTypingBack_KeepTheAuthorOfEach(bool isRecorderFirst)
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one\n\n\n\n");

		EditorUndoTestHost.Pane first = await host.OpenAsync(Options(isFlowing: false), uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(Options(isFlowing: false), uri);

		Become("ada");
		second.Editor.Document.Insert(second.Editor.Document.TextLength, "end");
		Become("grace");
		first.Editor.Document.Insert(0, "// ");
		Become("agent");

		if (!isRecorderFirst)
			await second.View.PublishPendingEditsAsync(TestContext.CancellationToken);

		await host.Histories.PublishAsync(first.History, TestContext.CancellationToken);

		Assert.AreEqual(("// one\n\n\n\nend", "// one\n\n\n\nend"), (first.Editor.Text, second.Editor.Text));
		Assert.AreSequenceEqual(["Edit by ada", "Edit by grace"], Steps(first.History));
	}

	[TestMethod]
	public async Task TwoWhoTypeIntoOneHeldBackText_HaveAStepEach()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(Options(isFlowing: false), uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(Options(isFlowing: false), uri);

		Become("ada");
		second.Editor.Document.Insert(3, " two");
		second.Editor.Document.Insert(7, " three");
		Become("grace");
		second.Editor.Document.Insert(0, "zero ");
		Become("agent");

		await host.Histories.PublishAsync(first.History, TestContext.CancellationToken);

		Assert.AreEqual(("zero one two three", "zero one two three"), (first.Editor.Text, second.Editor.Text));
		Assert.AreSequenceEqual(["Edit by grace", "Edit by ada"], Steps(first.History));

		Assert.AreEqual(UndoOutcome.Applied, (await first.History.ForAuthor("grace").UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(("one two three", "one two three"), (first.Editor.Text, second.Editor.Text));
	}

	[TestMethod]
	public async Task TheTypingThatAViewHeldBackWhenItTookTheRecordingOver_BelongsToWhoeverTypedIt()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(Options(isFlowing: true), uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(Options(isFlowing: true), uri);

		Become("ada");
		second.Editor.Document.Insert(3, " two");
		Become("agent");

		using (UndoGroup close = host.Histories.UndoTracker.BeginGroup("Close pane", "agent"))
		{
			host.Close(first);
			second.Editor.Document.Insert(0, "// ");
		}

		Assert.AreSequenceEqual(["Close pane by agent", "Edit by ada"], Steps(second.History));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(second.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("one two", second.Editor.Text);
	}

	[TestMethod]
	public async Task TheKeyOfTheEditor_UndoesTheFirstTypingThatAnotherViewHoldsBack()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(uri: uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(uri: uri);

		Assert.IsFalse(second.Editor.Undo(), "Nothing was typed.");

		second.Editor.Document.Insert(3, " two");

		Assert.IsTrue(host.Histories.HasPendingChanges(first.History));
		Assert.IsTrue(second.Editor.Undo());
		Assert.AreEqual(("one", "one"), (first.Editor.Text, second.Editor.Text));
	}

	[TestMethod]
	public async Task TheKeyOfTheEditor_OffersNoRedoWhileAnotherViewHoldsTypingBack()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(uri: uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(uri: uri);

		first.Editor.Document.Insert(0, "zero ");

		Assert.IsFalse(host.Histories.HasPendingChanges(first.History), "The recording view has its typing in the history already.");
		Assert.IsTrue(first.Editor.Undo());
		Assert.IsTrue(first.Editor.CanRedo);

		second.Editor.Document.Insert(3, " two");

		Assert.IsFalse(first.Editor.Redo());
		Assert.AreEqual(("one", "one two"), (first.Editor.Text, second.Editor.Text));
	}

	private static TextDocumentEdit InsertAtStart(string path) => new(
		DocumentUri.FromLocalPath(path),
		[new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), "-- ")]
	);
}
