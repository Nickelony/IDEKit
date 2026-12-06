using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;
#if AVALONIA
using Avalonia;
using Avalonia.Threading;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>The <see cref="DiffPanel"/> scenarios that run identically across the editor bindings.</summary>
public abstract class DiffPanelTestsBase
{
	private const string Original = "one\ntwo\nthree\nfour\nfive\n";
	private const string Modified = "one\nTWO\nthree\nfour\nFIVE\n";

	private static DiffPanel CreatePanel(string original = Original, string modified = Modified)
	{
		var panel = new DiffPanel { OriginalText = original };
		panel.ModifiedText = modified;

		return panel;
	}

	[TestMethod]
	public void Texts_Assigned_ComputeTheDiffAndRaiseDiffUpdated()
	{
		var panel = new DiffPanel();
		int updates = 0;

		panel.DiffUpdated += (_, e) =>
		{
			updates++;
			Assert.AreSame(panel.Result, e.Result);
		};

		panel.OriginalText = Original;
		panel.ModifiedText = Modified;

		Assert.AreEqual(2, updates);
		Assert.HasCount(2, panel.Result.Hunks);
		Assert.AreEqual(Original, panel.OriginalText);
		Assert.AreEqual(Modified, panel.ModifiedText);
	}

	[TestMethod]
	public void RevertHunk_RestoresTheOriginalLines_AndOneUndoBringsTheChangeBack()
	{
		DiffPanel panel = CreatePanel();

		Assert.IsTrue(panel.RevertHunk(panel.Result.Hunks[0]));

		Assert.AreEqual("one\ntwo\nthree\nfour\nFIVE\n", panel.ModifiedText);
		Assert.HasCount(1, panel.Result.Hunks);

		panel.ModifiedEditor.Document.UndoStack.Undo();

		Assert.AreEqual(Modified, panel.ModifiedText);
	}

	[TestMethod]
	public void RevertHunk_WhileTheModifiedSideIsReadOnly_StillRevertsForTheCallOfTheHost()
	{
		DiffPanel panel = CreatePanel();

		panel.IsModifiedReadOnly = true;

		Assert.IsTrue(panel.RevertHunk(panel.Result.Hunks[0]));
		Assert.HasCount(1, panel.Result.Hunks);
		Assert.IsTrue(panel.IsModifiedReadOnly);
	}

	[TestMethod]
	public void StageHunk_CopiesTheModifiedLinesIntoTheOriginalAndRaisesOriginalTextChanged()
	{
		DiffPanel panel = CreatePanel();
		int changes = 0;

		panel.OriginalTextChanged += (_, _) => changes++;

		Assert.IsTrue(panel.StageHunk(panel.Result.Hunks[1]));

		Assert.AreEqual("one\ntwo\nthree\nfour\nFIVE\n", panel.OriginalText);
		Assert.AreEqual(Modified, panel.ModifiedText);
		Assert.IsGreaterThan(0, changes);
		Assert.HasCount(1, panel.Result.Hunks);
	}

	[TestMethod]
	public void RevertHunkAndStageHunk_AHunkOfAnotherDiff_ThrowAndChangeNothing()
	{
		DiffPanel panel = CreatePanel();
		DiffPanel other = CreatePanel();

		// A hunk of another panel and a hunk of an older diff of this panel both fall inside the texts, which is what makes them dangerous.
		DiffHunk foreign = other.Result.Hunks[0];
		DiffHunk older = panel.Result.Hunks[0];

		panel.ModifiedEditor.Document.Insert(0, "added\n");
		panel.Refresh();

		Assert.AreEqual("added\n" + Modified, panel.ModifiedText);

		ArgumentException revert = Assert.Throws<ArgumentException>(() => panel.RevertHunk(foreign));

		Assert.Contains("not a hunk of Result", revert.Message);
		Assert.Throws<ArgumentException>(() => panel.StageHunk(foreign));
		Assert.Throws<ArgumentException>(() => panel.RevertHunk(older));
		Assert.Throws<ArgumentException>(() => panel.StageHunk(older));

		Assert.AreEqual("added\n" + Modified, panel.ModifiedText);
		Assert.AreEqual(Original, panel.OriginalText);
	}

	[TestMethod]
	public void RevertHunk_DuringThePauseAfterAnEdit_OnlyComputesTheDiff()
	{
		DiffPanel panel = CreatePanel();
		DiffHunk stale = panel.Result.Hunks[0];

		panel.ModifiedEditor.Document.Insert(0, "added\n");

		Assert.IsFalse(panel.RevertHunk(stale), "A call in the pause only computes the diff.");

		Assert.AreEqual("added\n" + Modified, panel.ModifiedText);
		Assert.AreEqual(3, panel.Result.Hunks.Count);
	}

	[TestMethod]
	public void StageHunk_DuringThePauseAfterAnEdit_OnlyComputesTheDiffAndReturnsFalse()
	{
		DiffPanel panel = CreatePanel();
		DiffHunk stale = panel.Result.Hunks[0];

		panel.ModifiedEditor.Document.Insert(0, "added\n");

		Assert.IsFalse(panel.StageHunk(stale));
		Assert.AreEqual(Original, panel.OriginalText);
		Assert.AreEqual(3, panel.Result.Hunks.Count);
	}

	[TestMethod]
	public void GoToNextChangeAndPreviousChange_MoveTheCaretBetweenTheHunks()
	{
		DiffPanel panel = CreatePanel();

		Assert.IsTrue(panel.GoToNextChange());
		Assert.AreEqual(2, panel.ModifiedEditor.TextArea.Caret.Line);

		Assert.IsTrue(panel.GoToNextChange());
		Assert.AreEqual(5, panel.ModifiedEditor.TextArea.Caret.Line);

		Assert.IsFalse(panel.GoToNextChange());
		Assert.AreEqual(5, panel.ModifiedEditor.TextArea.Caret.Line);

		Assert.IsTrue(panel.GoToPreviousChange());
		Assert.AreEqual(2, panel.ModifiedEditor.TextArea.Caret.Line);

		Assert.IsFalse(panel.GoToPreviousChange());
	}

	[TestMethod]
	public void InlineLayout_ShowsTheUnifiedTextAndNavigatesItsChanges()
	{
		DiffPanel panel = CreatePanel();

		panel.Layout = DiffLayoutMode.Inline;

		InlineDiffDocument expected = InlineDiffDocumentBuilder.Build(panel.Result);

		Assert.AreEqual(expected.Text, panel.InlineEditor.Document.Text);
		Assert.AreEqual(DiffLayoutMode.Inline, panel.Layout);

		Assert.IsTrue(panel.GoToNextChange());
		Assert.AreEqual(2, panel.InlineEditor.TextArea.Caret.Line);

		panel.ModifiedText = "one\ntwo\nthree\nfour\nfive\n";

		Assert.AreEqual(Original, panel.InlineEditor.Document.Text);
		Assert.IsFalse(panel.GoToNextChange());
	}

	[TestMethod]
	public void InlineLayout_EveryFillOfTheReadOnlyEditor_LeavesNoUndoHistory()
	{
		DiffPanel panel = CreatePanel();

		panel.Layout = DiffLayoutMode.Inline;

		Assert.IsTrue(panel.InlineEditor.IsReadOnly);
		Assert.IsFalse(panel.InlineEditor.Document.UndoStack.CanUndo);

		panel.ModifiedText = "one\nTWO\nthree\nfour\nfive\nsix\n";

		Assert.IsFalse(panel.InlineEditor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void Options_AnIgnoreWhitespaceMode_ComputesTheDiffAgain()
	{
		DiffPanel panel = CreatePanel("a\nb  \nc\n", "a\nb\nc\n");

		Assert.HasCount(1, panel.Result.Hunks);

		panel.Options = new DiffOptions { Comparison = LineComparisonMode.IgnoreTrailingWhitespace };

		Assert.IsEmpty(panel.Result.Hunks);
	}

	[TestMethod]
	public void IsModifiedReadOnly_FollowsTheModifiedEditor()
	{
		DiffPanel panel = CreatePanel();

		Assert.IsFalse(panel.IsModifiedReadOnly);
		Assert.IsTrue(panel.OriginalEditor.IsReadOnly);
		Assert.IsTrue(panel.InlineEditor.IsReadOnly);

		panel.IsModifiedReadOnly = true;

		Assert.IsTrue(panel.ModifiedEditor.IsReadOnly);
	}

	[TestMethod]
	public void SyntaxHighlighting_SetsEveryEditorOfThePanel_InOneCall()
	{
		DiffPanel panel = CreatePanel();
		IHighlightingDefinition? definition = HighlightingManager.Instance.GetDefinition("C#");

		Assert.IsNotNull(definition);

		panel.SyntaxHighlighting = definition;

		Assert.AreSame(definition, panel.SyntaxHighlighting);
		Assert.AreSame(definition, panel.OriginalEditor.SyntaxHighlighting);
		Assert.AreSame(definition, panel.ModifiedEditor.SyntaxHighlighting);
		Assert.AreSame(definition, panel.InlineEditor.SyntaxHighlighting);

		panel.SyntaxHighlighting = null;

		Assert.IsNull(panel.OriginalEditor.SyntaxHighlighting);
		Assert.IsNull(panel.InlineEditor.SyntaxHighlighting);
	}

	[TestMethod]
	public void ConfigureEditors_RunsTheActionOnEveryEditorOnce()
	{
		var panel = new DiffPanel();
		var seen = new List<object>();

		panel.ConfigureEditors(seen.Add);

		Assert.HasCount(3, seen);

		Assert.AreSequenceEqual(
			[panel.OriginalEditor, panel.ModifiedEditor, panel.InlineEditor],
			seen,
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		Assert.Throws<ArgumentNullException>(() => panel.ConfigureEditors(null!));
	}

	[TestMethod]
	public void Assignments_OfNull_AreRejected()
	{
		var panel = new DiffPanel();

		Assert.Throws<ArgumentNullException>(() => panel.OriginalText = null!);
		Assert.Throws<ArgumentNullException>(() => panel.ModifiedText = null!);
		Assert.Throws<ArgumentNullException>(() => panel.Options = null!);
		Assert.Throws<ArgumentNullException>(() => panel.RevertHunk(null!));
		Assert.Throws<ArgumentNullException>(() => panel.StageHunk(null!));
	}

	[TestMethod]
	public void DiffHighlightRendererAndHunkMargin_RejectMissingArguments()
	{
		var panel = new DiffPanel();

		Assert.Throws<ArgumentNullException>(() => new DiffHighlightRenderer(null!));
		Assert.Throws<ArgumentNullException>(() => new DiffHunkMargin(null!, hunk => hunk.Original, _ => { }));
		Assert.Throws<ArgumentNullException>(() => new DiffHighlightRenderer(panel.OriginalEditor.TextArea.TextView).Highlights = null!);
	}

	[TestMethod]
	public void HunkMargin_ClickOnTheLineOfAHunk_RevertsThatHunk()
	{
		DiffPanel panel = CreatePanel();

		using HostWindow host = TestHost.ShowInHostWindow(panel);

		TextView textView = panel.ModifiedEditor.TextArea.TextView;
		Assert.IsNotEmpty(textView.VisualLines);

		DiffHunkMargin margin = panel.ModifiedEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single();
		VisualLine line = textView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);

		Assert.IsTrue(margin.TryHandleClickAt(new Point(2.0, line.VisualTop - textView.VerticalOffset + 2.0)));
		Assert.AreEqual("one\ntwo\nthree\nfour\nFIVE\n", panel.ModifiedText);
	}

	[TestMethod]
	public void HunkMargin_ClickOnTheLineOfAHunk_RaisesHunkActionRequested_AndAHandlerKeepsThePanelTextsAsTheyAre()
	{
		DiffPanel panel = CreatePanel();
		var requests = new List<HunkActionRequestedEventArgs>();

		panel.HunkActionRequested += (_, e) =>
		{
			requests.Add(e);
			e.Handled = true;
		};

		using HostWindow host = TestHost.ShowInHostWindow(panel);

		TextView textView = panel.ModifiedEditor.TextArea.TextView;
		Assert.IsNotEmpty(textView.VisualLines);

		DiffHunkMargin margin = panel.ModifiedEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single();
		VisualLine line = textView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);

		Assert.IsTrue(margin.TryHandleClickAt(new Point(2.0, line.VisualTop - textView.VerticalOffset + 2.0)));

		HunkActionRequestedEventArgs request = Assert.ContainsSingle(requests);

		Assert.AreEqual(DiffHunkActionKind.Revert, request.Action);
		Assert.AreEqual(panel.Result.Hunks[0], request.Hunk);
		Assert.AreEqual(Modified, panel.ModifiedText);
	}

	[TestMethod]
	public void HunkMargin_ClickOnTheRevertIconOfAReadOnlyModifiedEditor_RaisesHunkActionRequested_AndKeepsTheText()
	{
		DiffPanel panel = CreatePanel();
		panel.IsModifiedReadOnly = true;

		var requests = new List<HunkActionRequestedEventArgs>();
		panel.HunkActionRequested += (_, e) => requests.Add(e);

		using HostWindow host = TestHost.ShowInHostWindow(panel);

		TextView textView = panel.ModifiedEditor.TextArea.TextView;
		Assert.IsNotEmpty(textView.VisualLines);

		DiffHunkMargin margin = panel.ModifiedEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single();
		VisualLine line = textView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);

		Assert.IsTrue(margin.TryHandleClickAt(new Point(2.0, line.VisualTop - textView.VerticalOffset + 2.0)));

		Assert.AreEqual(DiffHunkActionKind.Revert, Assert.ContainsSingle(requests).Action);
		Assert.AreEqual(Modified, panel.ModifiedText);
	}

	[TestMethod]
	public void Scrolling_TheModifiedEditor_ScrollsTheOriginalToTheFacingLine()
	{
		string[] lines = [.. Enumerable.Range(0, 300).Select(index => $"line {index}")];

		string original = string.Join('\n', lines);
		string modified = string.Join('\n', Enumerable.Repeat("added", 25).Concat(lines));

		DiffPanel panel = CreatePanel(original, modified);

		using HostWindow host = TestHost.ShowInHostWindow(panel);

		TextView modifiedView = panel.ModifiedEditor.TextArea.TextView;
		TextView originalView = panel.OriginalEditor.TextArea.TextView;

		Assert.IsNotEmpty(modifiedView.VisualLines);

		ScrollOffsetRestorer.Restore(panel.ModifiedEditor, 0.0, modifiedView.GetVisualTopByDocumentLine(150));

		TestHost.PumpDispatcher(host.Dispatcher, DispatcherPriority.Background);
		TestHost.PumpDispatcher(host.Dispatcher, DispatcherPriority.Background);

		// Modified line 150 faces original line 125, because 25 lines were added above.
		int facing = originalView.GetDocumentLineByVisualTop(originalView.VerticalOffset).LineNumber;

		Assert.IsTrue(
			Math.Abs(facing - 125) <= 1,
			$"the original editor shows line {facing}; modified offset {modifiedView.VerticalOffset}, original offset {originalView.VerticalOffset}, extent {originalView.DocumentHeight}"
		);
	}
}
