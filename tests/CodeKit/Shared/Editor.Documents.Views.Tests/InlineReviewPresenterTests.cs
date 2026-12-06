using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class InlineReviewPresenterTests
{
	// Two changes far enough apart to be two hunks.
	private const string Before = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n";
	private const string After = "ONE\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n";

	private static readonly DocumentOpenOptions s_openOptions = new() { NoBomEncodings = [TextEncoding.Utf8] };

	public required TestContext TestContext { get; set; }

	private static ArgbColor ColorOf(Brush brush)
	{
#if AVALONIA
		Color color = ((ISolidColorBrush)brush).Color;
#else
		Color color = ((SolidColorBrush)brush).Color;
#endif
		return new ArgbColor(A: color.A, R: color.R, G: color.G, B: color.B);
	}

	private static void SwitchToDark(HostWindow window)
	{
#if AVALONIA
		window.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif
	}

	[TestMethod]
	public void AnAppliedChange_TintsTheAddedLines_AndShowsTheRemovedLinesAsABlockAboveThem()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		Assert.AreEqual(After, host.Editor.Document.Text);

		DiffLineSpan[] tinted = [.. host.Highlights.Highlights.LineSpans];

		Assert.HasCount(2, tinted);
		Assert.AreEqual(new LineSpan(0, 1), tinted[0].Lines);
		Assert.AreEqual(new LineSpan(7, 1), tinted[1].Lines);
		Assert.IsTrue(tinted.All(span => span.Kind == DiffHighlightKind.Added));

		IReadOnlyList<ReviewBlock> blocks = host.Blocks.Blocks;

		Assert.HasCount(2, blocks);
		Assert.AreEqual(new ReviewBlock(LineIndex: 0, IsBelow: false, Lines: ["one\n"], Kind: DiffHighlightKind.Removed).LineIndex, blocks[0].LineIndex);
		Assert.AreEqual("one\n", Assert.ContainsSingle(blocks[0].Lines));
		Assert.AreEqual("eight\n", Assert.ContainsSingle(blocks[1].Lines));
		Assert.IsTrue(blocks.All(block => !block.IsBelow && block.Kind == DiffHighlightKind.Removed));

		Assert.HasCount(2, host.Editor.TextArea.LeftMargins.OfType<DiffHunkMargin>());
	}

	[TestMethod]
	public void AProposal_TintsTheLinesItWouldReplace_AndShowsTheProposedLinesAsABlockAfterThem()
	{
		using var host = PresenterHost.Create(applied: false, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		Assert.AreEqual(Before, host.Editor.Document.Text);

		DiffLineSpan[] tinted = [.. host.Highlights.Highlights.LineSpans];

		Assert.HasCount(2, tinted);
		Assert.IsTrue(tinted.All(span => span.Kind == DiffHighlightKind.Removed));

		IReadOnlyList<ReviewBlock> blocks = host.Blocks.Blocks;

		// The block of a hunk stands above the line that follows the lines it would replace, and below the last line when none follows.
		Assert.AreEqual(1, blocks[0].LineIndex);
		Assert.AreEqual("ONE\n", Assert.ContainsSingle(blocks[0].Lines));
		Assert.AreEqual(DiffHighlightKind.Added, blocks[0].Kind);
		Assert.AreEqual(8, blocks[1].LineIndex);
		Assert.IsFalse(blocks[1].IsBelow, "The trailing empty line of the editor is a line to stand above.");
	}

	[TestMethod]
	public void Constructor_ADocumentTheReviewDoesNotHold_Throws()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new InlineReviewPresenter(host.Editor, TestDocumentUris.Of(host.Path + ".other"), host.Session)
		);
	}

	[TestMethod]
	public void RejectingAHunk_OnAnAppliedChange_GivesTheEditorTheEarlierLines_AndTheMarksFollow()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		DiffHunk first = host.Session.Documents[0].Diff.Hunks[0];

		Assert.AreEqual(ChangeReviewOutcome.Completed, Await(host.Session.RejectHunkAsync(host.Uri, first)).Outcome);
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("one\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n", host.Editor.Document.Text);
		Assert.AreEqual(new LineSpan(7, 1), Assert.ContainsSingle(host.Highlights.Highlights.LineSpans).Lines);
		Assert.AreEqual(7, Assert.ContainsSingle(host.Blocks.Blocks).LineIndex);
		Assert.IsTrue(host.Editor.Document.UndoStack.CanUndo, "The earlier lines are one undo step of the editor.");

		host.Editor.Document.UndoStack.Undo();
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(After, host.Editor.Document.Text);
	}

	[TestMethod]
	public void AcceptingAHunk_OnAnAppliedChange_KeepsTheTextAndDropsTheMarksOfThatHunk_AndTheLastOneRaisesResolved()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		int resolved = 0;

		presenter.Resolved += (_, _) => resolved++;

		Await(host.Session.AcceptHunkAsync(host.Uri, host.Session.Documents[0].Diff.Hunks[0]));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(After, host.Editor.Document.Text);
		Assert.AreEqual(1, host.Highlights.Highlights.LineSpans.Count);
		Assert.AreEqual(0, resolved);

		Await(host.Session.AcceptHunkAsync(host.Uri, host.Session.Documents[0].Diff.Hunks[0]));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.IsEmpty(host.Highlights.Highlights.LineSpans);
		Assert.IsEmpty(host.Blocks.Blocks);
		Assert.AreEqual(1, resolved);
	}

	[TestMethod]
	public void AcceptingAHunk_OnAProposal_ReplacesTheLinesInTheEditorInOneUndoStep()
	{
		using var host = PresenterHost.Create(applied: false, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		Await(host.Session.AcceptHunkAsync(host.Uri, host.Session.Documents[0].Diff.Hunks[0]));
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.Editor.Document.Text);
		Assert.AreEqual(new LineSpan(7, 1), Assert.ContainsSingle(host.Highlights.Highlights.LineSpans).Lines);
		Assert.IsTrue(host.Editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void TypingInTheEditor_HidesTheMarksAtOnce_AndTheSessionDiffsTheNewTextAfterThePublication()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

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
	public void TypingInTheEditor_WithAViewThatPublishesOnRequest_ShowsTheMarksAgainOnceTypingPauses()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		host.Editor.Document.Insert(host.Editor.Document.TextLength, "typed\n");

		Assert.IsEmpty(host.Highlights.Highlights.LineSpans, "The marks are hidden while the editor holds text the session has not diffed.");

		// The view never publishes on its own, so the presenter has the session look at the document.
		PumpUntil(() => host.Highlights.Highlights.LineSpans.Count == 2);

		Assert.AreEqual(Before + "typed\n", host.Session.Documents[0].BeforeText);
		Assert.HasCount(2, host.Blocks.Blocks);
	}

	[TestMethod]
	public void ARenamedDocument_KeepsTheMarksOfThePresenter_AndTheIconsStillDecide()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		DocumentUri renamed = host.Rename("renamed.txt");

		Assert.AreEqual(ChangeReviewOutcome.Completed, Await(host.Session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.IsTrue(host.Session.TryGetDocument(renamed, out _), "The session lists the document under its new URI.");
		Assert.HasCount(2, host.Highlights.Highlights.LineSpans);
		Assert.HasCount(2, host.Blocks.Blocks);

		DiffHunk first = host.Session.Documents[0].Diff.Hunks[0];

		Assert.AreEqual(ChangeReviewOutcome.Completed, Await(host.Session.RejectHunkAsync(renamed, first)).Outcome);
		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(
			new LineSpan(7, 1),
			Assert.ContainsSingle(host.Highlights.Highlights.LineSpans).Lines,
			"The presenter follows the decision under the new URI."
		);
	}

	[TestMethod]
	public void Dispose_RemovesEveryMarkFromTheEditor()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		TextView textView = host.Editor.TextArea.TextView;

		var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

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
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using var first = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		TextEditor otherEditor = TestHost.CreateEditor(string.Empty);
		var otherView = new EditorDocumentView("other", otherEditor, publishDebounceDelay: null);

		Await(host.Coordinator.AttachViewAsync(host.Uri, otherView, TestContext.CancellationToken));

		using var second = new InlineReviewPresenter(otherEditor, host.Uri, host.Session);

		Assert.HasCount(2, otherEditor.TextArea.TextView.BackgroundRenderers.OfType<DiffHighlightRenderer>().Single().Highlights.LineSpans);

		Await(host.Session.AcceptHunkAsync(host.Uri, host.Session.Documents[0].Diff.Hunks[0]));

		TestHost.PumpDispatcher(host.Editor.Dispatcher, DispatcherPriority.Background);
		TestHost.PumpDispatcher(otherEditor.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(1, otherEditor.TextArea.TextView.BackgroundRenderers.OfType<DiffHighlightRenderer>().Single().Highlights.LineSpans.Count);
	}

	[TestMethod]
	public void ABlock_MakesItsLineTallerByItsRows_SoTheTextStaysBelowIt()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		TextView textView = host.Editor.TextArea.TextView;

		textView.EnsureVisualLines();

		VisualLine first = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 1);
		VisualLine second = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 2);

		Assert.IsGreaterThan(second.Height * 1.5, first.Height, "The first line carries a block of one row above its text.");

		// The row adds one line height whatever gap the engine puts around a line, and the text starts where the row ends.
		Assert.AreEqual(second.Height * 2.0, first.Height, delta: 0.5);
		Assert.AreEqual(second.Height, first.GetTextLineVisualYPosition(first.TextLines[0], VisualYPosition.TextTop) - first.VisualTop, delta: 0.5);
	}

	[TestMethod]
	public void ABlock_AboveALineThatAnotherElementReservesRowsAbove_StandsAboveThem()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		TextView textView = host.Editor.TextArea.TextView;

		textView.EnsureVisualLines();

		double block = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 1).Height;

		var rowGenerator = new RowAboveFirstLineGenerator(textView);

		textView.ElementGenerators.Add(rowGenerator);
		textView.Redraw();
		textView.EnsureVisualLines();

		VisualLine first = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 1);

		Assert.AreEqual(
			expected: block + textView.DefaultLineHeight,
			actual: first.Height,
			delta: 0.5,
			message: "The rows of the block and of the other element add up."
		);

		Assert.AreEqual(
			expected: block,
			actual: first.GetTextLineVisualYPosition(first.TextLines[0], VisualYPosition.TextTop) - first.VisualTop,
			delta: 0.5,
			message: "The text starts below both rows."
		);

		// The engine draws every element from the top of the line, so the row stands below the removed line of the block, not over it.
		Assert.AreEqual(
			expected: block - textView.DefaultLineHeight,
			actual: TopOfRowIn(rowGenerator, textView) - (first.VisualTop - textView.VerticalOffset),
			delta: 0.5,
			message: "The other row starts where the rows of the block end."
		);
	}

	[TestMethod]
	public void TheBlockRows_AfterASwitchToDark_TakeTheDarkValueOfTheRemovedLineKeyOfTheDiffPanel()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		Assert.AreEqual(new ArgbColor(A: 0x30, R: 0xF8, G: 0x51, B: 0x49), ColorOf(host.Blocks.RemovedTint));

		SwitchToDark(window);

		Assert.AreEqual(new ArgbColor(A: 0x40, R: 0xF8, G: 0x51, B: 0x49), ColorOf(host.Blocks.RemovedTint));
	}

	[TestMethod]
	[DataRow("a\tb", 4, "a   b")]
	[DataRow("\tx", 4, "    x")]
	[DataRow("abcd\te", 4, "abcd    e")]
	[DataRow("ab\tc", 8, "ab      c")]
	[DataRow("a\t\tb", 2, "a   b")]
	[DataRow("no tab", 4, "no tab")]
	[DataRow("a\tb", 0, "a b")]
	public void ABlockRow_LaysATabOutAtTheNextTabStop_AsTheEditorDoes(string text, int tabSize, string expected) =>
		Assert.AreEqual(expected, ReviewBlockGenerator.ExpandTabs(text, tabSize));

	[TestMethod]
	public void ALineThatCarriesABlock_HasNoCaretStopBeforeTheBlock_SoLeftLeavesTheLineAtOnce()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

		TextView textView = host.Editor.TextArea.TextView;

		textView.EnsureVisualLines();

		// The first line carries a block of one row above it. The block has no length in the document, so the stop in front of the text stands at the
		// same offset as the stop in front of the block, and the first of the two is the one to leave out.
		VisualLine visualLine = textView.GetOrConstructVisualLine(host.Editor.Document.GetLineByNumber(1));

		host.Editor.TextArea.Caret.Offset = 0;

		int lineStart = host.Editor.TextArea.Caret.VisualColumn;

		Assert.AreEqual(1, lineStart, "The caret at the start of the line stands after the block.");

		Assert.AreEqual(
			-1,
			Next(visualLine, lineStart, LogicalDirection.Backward),
			"Left goes to the previous line, not to the column before the block."
		);

		Assert.AreEqual(lineStart, Next(visualLine, -1, LogicalDirection.Forward), "Entering the line from above stops in front of the text.");
		Assert.AreEqual(lineStart + 1, Next(visualLine, lineStart, LogicalDirection.Forward));
		Assert.AreEqual(lineStart, Next(visualLine, lineStart + 1, LogicalDirection.Backward));
	}

	[TestMethod]
	public void TheAcceptIcon_KeepsTheHunk_AndTheRejectIcon_GivesTheEditorTheEarlierLines()
	{
		using var host = PresenterHost.Create(applied: true, TestContext.CancellationToken);
		using HostWindow window = TestHost.ShowInHostWindow(host.Editor);
		using var presenter = new InlineReviewPresenter(host.Editor, host.Uri, host.Session);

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

	private static int Next(VisualLine line, int visualColumn, LogicalDirection direction) =>
		line.GetNextCaretPosition(visualColumn, direction, mode: CaretPositioningMode.Normal, allowVirtualSpace: false);

	private static void PumpUntil(Func<bool> condition)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(10);

		while (!condition())
		{
			Assert.IsLessThan(deadline, DateTime.UtcNow, "The condition did not hold in time.");
			Pump();
			Thread.Sleep(5);
		}
	}

	private static void Pump() =>
#if AVALONIA
		TestHost.PumpDispatcher(Dispatcher.UIThread, DispatcherPriority.Background);
#else
		TestHost.PumpDispatcher(Dispatcher.CurrentDispatcher, DispatcherPriority.Background);
#endif

	// A document of a temporary file with an editor and its view, and a review of one change to it.
	private static double TopOfRowIn(RowAboveFirstLineGenerator generator, TextView textView)
	{
		Canvas row = generator.Row ?? throw new InvalidOperationException("The generator built no row.");
#if AVALONIA
		return (row.TranslatePoint(new Point(0.0, 0.0), textView) ?? throw new InvalidOperationException("The row is not in the text view.")).Y;
#else
		return row.TranslatePoint(new Point(0.0, 0.0), textView).Y;
#endif
	}

	/// <summary>Reserves one row above the text of the first line, as the row of a code lens does.</summary>
	private sealed class RowAboveFirstLineGenerator(TextView textView) : VisualLineElementGenerator
	{
		internal Canvas? Row { get; private set; }

		public override int GetFirstInterestedOffset(int startOffset)
		{
			DocumentLine line = CurrentContext.VisualLine.FirstDocumentLine;
			return line.LineNumber == 1 && startOffset <= line.Offset ? line.Offset : -1;
		}

		public override VisualLineElement ConstructElement(int offset)
		{
			double lineHeight = textView.DefaultLineHeight;

			var row = new Canvas
			{
				Width = 0.0,
				Height = lineHeight * 2.0,
				UseLayoutRounding = false,
			};

			TextBlock.SetBaselineOffset(row, lineHeight + textView.DefaultBaseline);
			Row = row;

			return new InlineObjectElement(0, row);
		}
	}

	private sealed class PresenterHost : IDisposable
	{
		private readonly TemporaryFolder _directory = new();
		private readonly DocumentStore _store = new(new LocalDocumentFileSystem());

		private PresenterHost()
		{
			Path = _directory.GetFilePath("document.txt");
			Uri = TestDocumentUris.Of(Path);
			Editor = TestHost.CreateEditor(string.Empty);
			View = new EditorDocumentView("view", Editor, publishDebounceDelay: null);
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

			DocumentViewCoordinatorOpenResult opened = Await(
				host.Coordinator.OpenWithViewAsync(filePath: host.Path, view: host.View, options: s_openOptions, cancellationToken)
			);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome, opened.Failure?.Message);

			if (applied)
			{
				host.Replace(After, cancellationToken);

				host.Session = Started(
					Await(ChangeReviewSession.StartAppliedAsync(host.Coordinator, [new AppliedChange(host.Uri, Before)], cancellationToken))
				);
			}
			else
			{
				host.Session = Started(
					Await(ChangeReviewSession.StartAsync(host.Coordinator, [new ChangeProposal(host.Uri, After)], cancellationToken))
				);
			}

			return host;
		}

		private static ChangeReviewSession Started(ChangeReviewStartResult result) =>
			result.Session ?? throw new AssertFailedException($"The review did not start: {result.Outcome}.");

		// Renames the file of the document through the coordinator, so the store gives the document its new URI.
		internal DocumentUri Rename(string newName)
		{
			Assert.IsTrue(_store.TryGetSnapshot(Uri, out DocumentSnapshot? current));

			string newPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, newName);

			DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = Await(
				Coordinator.RenameAsync(new DocumentRenameRequest(current.Identity, current.OnDiskStamp, newPath))
			);

			Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);

			return TestDocumentUris.Of(newPath);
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
