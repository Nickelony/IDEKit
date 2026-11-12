using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
using Nickelony.Toolkit.TextFiles;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diff;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class InlineReviewPresenterTests
{
	// Two changes far enough apart to be two hunks.
	private const string Before = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n";
	private const string After = "ONE\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void AnAppliedChange_TintsTheAddedLines_AndShowsTheRemovedLinesAsABlockAboveThem()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		Assert.AreEqual(After, host.Editor.Document.Text);

		DiffLineSpan[] tinted = [.. host.Highlights.Highlights.LineSpans];

		Assert.HasCount(2, tinted);
		Assert.AreEqual(new LineSpan(0, 1), tinted[0].Lines);
		Assert.AreEqual(new LineSpan(7, 1), tinted[1].Lines);
		Assert.IsTrue(tinted.All(span => span.Kind == DiffHighlightKind.Added));

		IReadOnlyList<ReviewBlock> blocks = host.Blocks.Blocks;

		Assert.HasCount(2, blocks);
		Assert.AreEqual(new ReviewBlock(Line: 0, Below: false, Lines: ["one\n"], Kind: DiffHighlightKind.Removed).Line, blocks[0].Line);
		Assert.AreEqual("one\n", Assert.ContainsSingle(blocks[0].Lines));
		Assert.AreEqual("eight\n", Assert.ContainsSingle(blocks[1].Lines));
		Assert.IsTrue(blocks.All(block => !block.Below && block.Kind == DiffHighlightKind.Removed));

		Assert.HasCount(2, host.Editor.TextArea.LeftMargins.OfType<DiffHunkMargin>());
	}

	[TestMethod]
	public void AProposal_TintsTheLinesItWouldReplace_AndShowsTheProposedLinesAsABlockAfterThem()
	{
		using PresenterHost host = PresenterHost.Create(applied: false, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		Assert.AreEqual(Before, host.Editor.Document.Text);

		DiffLineSpan[] tinted = [.. host.Highlights.Highlights.LineSpans];

		Assert.HasCount(2, tinted);
		Assert.IsTrue(tinted.All(span => span.Kind == DiffHighlightKind.Removed));

		IReadOnlyList<ReviewBlock> blocks = host.Blocks.Blocks;

		// The block of a hunk stands above the line that follows the lines it would replace, and below the last line when none follows.
		Assert.AreEqual(1, blocks[0].Line);
		Assert.AreEqual("ONE\n", Assert.ContainsSingle(blocks[0].Lines));
		Assert.AreEqual(DiffHighlightKind.Added, blocks[0].Kind);
		Assert.AreEqual(8, blocks[1].Line);
		Assert.IsFalse(blocks[1].Below, "The trailing empty line of the editor is a line to stand above.");
	}

	[TestMethod]
	public void Constructor_ADocumentTheReviewDoesNotHold_Throws()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		Assert.ThrowsExactly<ArgumentException>(() => new InlineReviewPresenter(host.Editor, host.Session, TestDocumentUris.Of(host.Path + ".other")));
	}

	[TestMethod]
	public void RejectHunkAsync_OnAnAppliedChange_GivesTheEditorTheEarlierLines_AndTheMarksFollow()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		DiffHunk first = host.Session.Documents[0].Diff.Hunks[0];

		Assert.AreEqual(ChangeReviewOutcome.Completed, Await(presenter.RejectHunkAsync(first)).Outcome);
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("one\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n", host.Editor.Document.Text);
		Assert.AreEqual(new LineSpan(7, 1), Assert.ContainsSingle(host.Highlights.Highlights.LineSpans).Lines);
		Assert.AreEqual(7, Assert.ContainsSingle(host.Blocks.Blocks).Line);
		Assert.IsTrue(host.Editor.Document.UndoStack.CanUndo, "The earlier lines are one undo step of the editor.");

		host.Editor.Document.UndoStack.Undo();
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(After, host.Editor.Document.Text);
	}

	[TestMethod]
	public void AcceptHunkAsync_OnAnAppliedChange_KeepsTheTextAndDropsTheMarksOfThatHunk_AndTheLastOneRaisesResolved()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		int resolved = 0;

		presenter.Resolved += (_, _) => resolved++;

		Await(presenter.AcceptHunkAsync(host.Session.Documents[0].Diff.Hunks[0]));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(After, host.Editor.Document.Text);
		Assert.AreEqual(1, host.Highlights.Highlights.LineSpans.Count);
		Assert.AreEqual(0, resolved);

		Await(presenter.AcceptHunkAsync(host.Session.Documents[0].Diff.Hunks[0]));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.IsEmpty(host.Highlights.Highlights.LineSpans);
		Assert.IsEmpty(host.Blocks.Blocks);
		Assert.AreEqual(1, resolved);
	}

	[TestMethod]
	public void AcceptHunkAsync_OnAProposal_ReplacesTheLinesInTheEditorInOneUndoStep()
	{
		using PresenterHost host = PresenterHost.Create(applied: false, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		Await(presenter.AcceptHunkAsync(host.Session.Documents[0].Diff.Hunks[0]));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.Editor.Document.Text);
		Assert.AreEqual(new LineSpan(7, 1), Assert.ContainsSingle(host.Highlights.Highlights.LineSpans).Lines);
		Assert.IsTrue(host.Editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void TypingInTheEditor_HidesTheMarksAtOnce_AndTheSessionDiffsTheNewTextAfterThePublication()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		host.Editor.Document.Insert(host.Editor.Document.TextLength, "typed\n");

		Assert.IsEmpty(host.Highlights.Highlights.LineSpans, "Marks that name the lines of older text would sit on the wrong lines.");
		Assert.IsEmpty(host.Blocks.Blocks);

		Await(host.Coordinator.PublishPendingEditsAsync(host.Uri, TestContext.CancellationToken));
		Await(host.Session.RefreshAsync(TestContext.CancellationToken));

		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.HasCount(2, host.Highlights.Highlights.LineSpans);
		Assert.AreEqual(Before + "typed\n", host.Session.Documents[0].BeforeText, "The typed line is on both sides, so no hunk reverts it.");
		Assert.AreEqual(After + "typed\n", host.Session.Documents[0].AfterText);
	}

	[TestMethod]
	public void Dispose_RemovesEveryMarkFromTheEditor()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		TextView textView = host.Editor.TextArea.TextView;

		var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		presenter.Dispose();

		Assert.IsEmpty(textView.BackgroundRenderers.OfType<DiffHighlightRenderer>());
		Assert.IsEmpty(textView.ElementGenerators.OfType<ReviewBlockGenerator>());
		Assert.IsEmpty(host.Editor.TextArea.LeftMargins.OfType<DiffHunkMargin>());

		// A change after the disposal reaches no presenter.
		Await(host.Session.RejectAllAsync(TestContext.CancellationToken));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(Before, host.Editor.Document.Text);
	}

	[TestMethod]
	public void ASecondPresenter_OverAnotherEditorOfTheDocument_FollowsTheDecisionOfTheFirst()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var first = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		TextEditor otherEditor = TestHost.CreateEditor(string.Empty);
		var otherView = new EditorDocumentView("other", otherEditor, publishDelay: null);

		Await(host.Coordinator.AttachViewAsync(host.Uri, otherView, TestContext.CancellationToken));

		using var second = new InlineReviewPresenter(otherEditor, host.Session, host.Uri);

		Assert.HasCount(2, otherEditor.TextArea.TextView.BackgroundRenderers.OfType<DiffHighlightRenderer>().Single().Highlights.LineSpans);

		Await(first.AcceptHunkAsync(host.Session.Documents[0].Diff.Hunks[0]));

		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);
		TestHost.PumpDispatcher(otherEditor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(1, otherEditor.TextArea.TextView.BackgroundRenderers.OfType<DiffHighlightRenderer>().Single().Highlights.LineSpans.Count);
	}

	[TestMethod]
	public void ABlock_MakesItsLineTallerByItsRows_SoTheTextStaysBelowIt()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		TextView textView = host.Editor.TextArea.TextView;

		textView.EnsureVisualLines();

		VisualLine first = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 1);
		VisualLine second = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 2);

		Assert.IsGreaterThan(second.Height * 1.5, first.Height, "The first line carries a block of one row above its text.");
	}

	[TestMethod]
	public void TheAcceptIcon_KeepsTheHunk_AndTheRejectIcon_GivesTheEditorTheEarlierLines()
	{
		using PresenterHost host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Session, host.Uri);

		ChangeReviewOutcome? outcome = null;

		EventHandler<ReviewActionCompletedEventArgs> completed = (_, e) => outcome = e.Result.Outcome;

		presenter.ReviewActionCompleted += completed;

		DiffHunkMargin[] margins = [.. host.Editor.TextArea.LeftMargins.OfType<DiffHunkMargin>()];
		TextView textView = host.Editor.TextArea.TextView;

		textView.EnsureVisualLines();

		VisualLine firstLine = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 1);
		double y = firstLine.VisualTop - textView.VerticalOffset + 2.0;

		Assert.IsTrue(margins[1].TryHandleClickAt(new Point(2.0, y)));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(ChangeReviewOutcome.Completed, outcome);
		Assert.AreEqual("one\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n", host.Editor.Document.Text);
	}

	// The editor and its view belong to the test thread, whose dispatcher the view and the coordinator reach, so a wait keeps that dispatcher running.
	private static T Await<T>(Task<T> task)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(10);

		while (!task.IsCompleted)
		{
			Assert.IsLessThan(deadline, DateTime.UtcNow, "The operation did not complete.");
			Pump();
			Thread.Sleep(1);
		}

		return task.GetAwaiter().GetResult();
	}

	private static void Await(Task task)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(10);

		while (!task.IsCompleted)
		{
			Assert.IsLessThan(deadline, DateTime.UtcNow, "The operation did not complete.");
			Pump();
			Thread.Sleep(1);
		}

		task.GetAwaiter().GetResult();
	}

	private static void Pump() =>
#if AVALONIAEDIT
		TestHost.PumpDispatcher(Dispatcher.UIThread, DispatcherPriority.Background);
#else
		TestHost.PumpDispatcher(Dispatcher.CurrentDispatcher, DispatcherPriority.Background);
#endif

	// A document of a temporary file with an editor and its view, and a review of one change to it.
	private sealed class PresenterHost : IDisposable
	{
		private readonly TemporaryDirectory _directory = new();
		private readonly DocumentStore _store = new(new LocalDocumentFileSystem());

		private PresenterHost()
		{
			Path = _directory.GetFilePath("document.txt");
			Uri = TestDocumentUris.Of(Path);
			Editor = TestHost.CreateEditor(string.Empty);
			View = new EditorDocumentView("view", Editor, publishDelay: null);
			Coordinator = new DocumentViewCoordinator(_store, View.Dispatcher);
		}

		internal string Path { get; }

		internal DocumentUri Uri { get; }

		internal TextEditor Editor { get; }

		internal EditorDocumentView View { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal ChangeReviewSession Session { get; private set; } = null!;

		internal DiffHighlightRenderer Highlights => Editor.TextArea.TextView.BackgroundRenderers.OfType<DiffHighlightRenderer>().Single();

		internal ReviewBlockGenerator Blocks => Editor.TextArea.TextView.ElementGenerators.OfType<ReviewBlockGenerator>().Single();

		// The body runs to its end on the calling thread, which the test must stay on because the editor belongs to it.
		internal static PresenterHost Create(bool applied, CancellationToken cancellationToken)
		{
			var host = new PresenterHost();

			File.WriteAllText(host.Path, Before);

			DocumentViewCoordinatorOpenResult opened = Await(host.Coordinator.OpenWithViewAsync(filePath: host.Path, options: s_openOptions, view: host.View, cancellationToken));

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome, opened.Failure?.Message);

			if (applied)
			{
				host.Replace(After, cancellationToken);
				host.Session = Await(ChangeReviewSession.StartAppliedAsync(host.Coordinator, [new AppliedChange(host.Uri, Before)], cancellationToken));
			}
			else
			{
				host.Session = Await(ChangeReviewSession.StartAsync(host.Coordinator, [new ChangeProposal(host.Uri, After)], cancellationToken));
			}

			return host;
		}

		// Changes the document through the coordinator, so the editor follows, as the reload of an outside write does.
		private void Replace(string text, CancellationToken cancellationToken)
		{
			Assert.IsTrue(_store.TryGetSnapshot(Uri, out DocumentSnapshot? snapshot));

			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = Await(
				Coordinator.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat), cancellationToken)
			);

			Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		}

		public void Dispose()
		{
			Session.Dispose();

			Await(Coordinator.DisposeAsync().AsTask());
			Await(_store.DisposeAsync().AsTask());

			_directory.Dispose();
		}
	}
}
