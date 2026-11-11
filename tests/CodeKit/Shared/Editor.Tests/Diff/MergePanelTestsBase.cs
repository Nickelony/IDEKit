using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;
#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diff;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>The <see cref="MergePanel"/> scenarios that run identically across the editor bindings.</summary>
public abstract class MergePanelTestsBase
{
	private const string Base = "a\nb\nc\nd\ne\n";
	private const string Current = "a\nX\nc\nY\ne\n";
	private const string Incoming = "a\nP\nc\nQ\ne\n";

	private const string FirstMarkers = "<<<<<<< ours\nX\n=======\nP\n>>>>>>> theirs\n";
	private const string SecondMarkers = "<<<<<<< ours\nY\n=======\nQ\n>>>>>>> theirs\n";

	private static MergePanel CreatePanel()
	{
		var panel = new MergePanel();
		panel.Load(Base, Current, Incoming);

		return panel;
	}

	[TestMethod]
	public void Load_ShowsTheThreeTextsAndTheMergeWithTheMarkersOfEveryOpenConflict()
	{
		var panel = new MergePanel();
		ResolutionChangedEventArgs? raised = null;

		panel.ResolutionChanged += (_, e) => raised = e;
		panel.Load(Base, Current, Incoming);

		Assert.AreEqual(Base, panel.BaseEditor.Document.Text);
		Assert.AreEqual(Current, panel.CurrentEditor.Document.Text);
		Assert.AreEqual(Incoming, panel.IncomingEditor.Document.Text);
		Assert.AreEqual("a\n" + FirstMarkers + "c\n" + SecondMarkers + "e\n", panel.ResultText);
		Assert.AreEqual(2, panel.UnresolvedCount);
		Assert.IsFalse(panel.IsResolved);
		Assert.IsNotNull(raised);
		Assert.AreEqual(2, raised.UnresolvedCount);
		Assert.AreSame(panel.Result, raised.Result);
		Assert.IsTrue(panel.CurrentEditor.IsReadOnly);
		Assert.IsTrue(panel.IncomingEditor.IsReadOnly);
		Assert.IsTrue(panel.BaseEditor.IsReadOnly);
		Assert.IsFalse(panel.ResultEditor.IsReadOnly);
	}

	[TestMethod]
	[DataRow(MergeResolution.AcceptCurrent, "X\n", MergeConflictState.Current)]
	[DataRow(MergeResolution.AcceptIncoming, "P\n", MergeConflictState.Incoming)]
	[DataRow(MergeResolution.AcceptBoth, "X\nP\n", MergeConflictState.Both)]
	[DataRow(MergeResolution.Ignore, "b\n", MergeConflictState.Ignored)]
	public void Resolve_WritesTheResolutionIntoTheResult_AndOneUndoReopensTheConflict(MergeResolution resolution, string lines, MergeConflictState state)
	{
		MergePanel panel = CreatePanel();
		MergeSegment first = panel.Result.Conflicts[0];

		var counts = new List<int>();
		panel.ResolutionChanged += (_, e) => counts.Add(e.UnresolvedCount);

		panel.Resolve(first, resolution);

		Assert.AreEqual("a\n" + lines + "c\n" + SecondMarkers + "e\n", panel.ResultText);
		Assert.AreEqual(state, panel.GetState(first));
		Assert.AreEqual(1, panel.UnresolvedCount);
		Assert.AreSequenceEqual([1], counts);

		panel.ResultEditor.Document.UndoStack.Undo();

		Assert.AreEqual("a\n" + FirstMarkers + "c\n" + SecondMarkers + "e\n", panel.ResultText);
		Assert.AreEqual(MergeConflictState.Unresolved, panel.GetState(first));
		Assert.AreEqual(2, panel.UnresolvedCount);
		Assert.AreSequenceEqual([1, 2], counts);
	}

	[TestMethod]
	public void Resolve_EveryConflict_ResolvesTheMerge_AndTheResultTextHoldsNoMarkers()
	{
		MergePanel panel = CreatePanel();
		var counts = new List<int>();

		panel.ResolutionChanged += (_, e) => counts.Add(e.UnresolvedCount);

		panel.Resolve(panel.Result.Conflicts[0], MergeResolution.AcceptIncoming);
		Assert.IsFalse(panel.IsResolved);

		panel.Resolve(panel.Result.Conflicts[1], MergeResolution.AcceptCurrent);

		Assert.IsTrue(panel.IsResolved);
		Assert.AreEqual(0, panel.UnresolvedCount);
		Assert.AreEqual("a\nP\nc\nY\ne\n", panel.ResultText);
		Assert.AreSequenceEqual([1, 0], counts);
	}

	[TestMethod]
	public void Resolve_AConflictThatIsAlreadySettled_TakesTheNewLines()
	{
		MergePanel panel = CreatePanel();
		MergeSegment first = panel.Result.Conflicts[0];

		panel.Resolve(first, MergeResolution.AcceptCurrent);
		panel.Resolve(first, MergeResolution.AcceptIncoming);

		Assert.AreEqual("a\nP\nc\n" + SecondMarkers + "e\n", panel.ResultText);
		Assert.AreEqual(MergeConflictState.Incoming, panel.GetState(first));
	}

	[TestMethod]
	public void ManualEdit_InsideAConflict_MarksItEdited_AndCountsItAsResolved()
	{
		MergePanel panel = CreatePanel();
		MergeSegment first = panel.Result.Conflicts[0];
		int raised = 0;

		panel.ResolutionChanged += (_, _) => raised++;

		panel.ResultEditor.Document.Replace(2, FirstMarkers.Length, "mine\n");

		Assert.AreEqual(MergeConflictState.Edited, panel.GetState(first));
		Assert.AreEqual(1, panel.UnresolvedCount);
		Assert.AreEqual(1, raised);
		Assert.AreEqual("a\nmine\nc\n" + SecondMarkers + "e\n", panel.ResultText);

		panel.ResultEditor.Document.Insert(2, "more ");

		Assert.AreEqual(1, raised);
		Assert.AreEqual("a\nmore mine\nc\n" + SecondMarkers + "e\n", panel.ResultText);
		Assert.AreSequenceEqual(["more mine\n"], [.. panel.Result.GetSegmentLines(first.Index)]);

		panel.Resolve(panel.Result.Conflicts[1], MergeResolution.AcceptIncoming);

		Assert.IsTrue(panel.IsResolved);
		Assert.AreEqual("a\nmore mine\nc\nQ\ne\n", panel.ResultText);
	}

	[TestMethod]
	public void ManualEdit_ThatKeepsTheMarkers_LeavesTheConflictOpen_UntilTheMarkersAreGone()
	{
		MergePanel panel = CreatePanel();
		MergeSegment first = panel.Result.Conflicts[0];

		panel.ResultEditor.Document.Insert(2 + "<<<<<<< ours\n".Length, "typed ");

		Assert.AreEqual(MergeConflictState.Unresolved, panel.GetState(first));
		Assert.AreEqual(2, panel.UnresolvedCount);

		panel.ResultEditor.Document.Replace(2, panel.ResultText.IndexOf(">>>>>>> theirs\n", StringComparison.Ordinal) + ">>>>>>> theirs\n".Length - 2, "typed X\n");

		Assert.AreEqual(MergeConflictState.Edited, panel.GetState(first));
		Assert.AreEqual(1, panel.UnresolvedCount);
	}

	[TestMethod]
	public void ManualEdit_RemovingAConflict_ThenUndo_BringsItBackWhereItWas()
	{
		MergePanel panel = CreatePanel();
		MergeSegment first = panel.Result.Conflicts[0];

		panel.ResultEditor.Document.Remove(2, FirstMarkers.Length);

		Assert.AreEqual(MergeConflictState.Edited, panel.GetState(first));
		Assert.AreEqual("a\nc\n" + SecondMarkers + "e\n", panel.ResultText);

		panel.ResultEditor.Document.UndoStack.Undo();

		Assert.AreEqual(MergeConflictState.Unresolved, panel.GetState(first));
		Assert.AreEqual(2, panel.UnresolvedCount);

		panel.Resolve(first, MergeResolution.AcceptIncoming);

		Assert.AreEqual("a\nP\nc\n" + SecondMarkers + "e\n", panel.ResultText);
	}

	[TestMethod]
	public void ManualEdit_OutsideEveryConflict_SettlesNothing_AndTheRegionsFollowTheText()
	{
		MergePanel panel = CreatePanel();
		int raised = 0;

		panel.ResolutionChanged += (_, _) => raised++;

		panel.ResultEditor.Document.Insert(0, "header\n");

		Assert.AreEqual(0, raised);
		Assert.AreEqual(2, panel.UnresolvedCount);

		panel.Resolve(panel.Result.Conflicts[0], MergeResolution.AcceptCurrent);

		Assert.AreEqual("header\na\nX\nc\n" + SecondMarkers + "e\n", panel.ResultText);
	}

	[TestMethod]
	public void ResolveAtCaret_ActsOnTheConflictThatHoldsTheCaret()
	{
		MergePanel panel = CreatePanel();

		panel.ResultEditor.CaretOffset = 0;

		Assert.IsNull(panel.ConflictAtCaret);
		Assert.IsFalse(panel.ResolveAtCaret(MergeResolution.AcceptCurrent));
		Assert.AreEqual(2, panel.UnresolvedCount);

		panel.ResultEditor.CaretOffset = panel.ResultText.IndexOf("Y\n", StringComparison.Ordinal);

		Assert.AreSame(panel.Result.Conflicts[1], panel.ConflictAtCaret);
		Assert.IsTrue(panel.ResolveAtCaret(MergeResolution.AcceptBoth));
		Assert.AreEqual("a\n" + FirstMarkers + "c\nY\nQ\ne\n", panel.ResultText);
	}

	[TestMethod]
	public void GoToNextConflictAndPreviousConflict_MoveTheCaretBetweenTheOpenConflicts_AndWrapAround()
	{
		MergePanel panel = CreatePanel();

		Assert.IsTrue(panel.GoToNextConflict());
		Assert.AreEqual(2, panel.ResultEditor.TextArea.Caret.Line);

		Assert.IsTrue(panel.GoToNextConflict());
		Assert.AreEqual(8, panel.ResultEditor.TextArea.Caret.Line);

		Assert.IsTrue(panel.GoToNextConflict());
		Assert.AreEqual(2, panel.ResultEditor.TextArea.Caret.Line);

		Assert.IsTrue(panel.GoToPreviousConflict());
		Assert.AreEqual(8, panel.ResultEditor.TextArea.Caret.Line);

		Assert.IsTrue(panel.GoToPreviousConflict());
		Assert.AreEqual(2, panel.ResultEditor.TextArea.Caret.Line);
	}

	[TestMethod]
	public void GoToNextConflict_SkipsSettledConflicts_AndReportsNoneWhenEveryConflictIsSettled()
	{
		MergePanel panel = CreatePanel();

		panel.Resolve(panel.Result.Conflicts[0], MergeResolution.AcceptCurrent);

		Assert.IsTrue(panel.GoToNextConflict());
		Assert.AreEqual(MergeConflictState.Unresolved, panel.GetState(panel.ConflictAtCaret!));

		panel.Resolve(panel.Result.Conflicts[1], MergeResolution.Ignore);

		Assert.IsFalse(panel.GoToNextConflict());
		Assert.IsFalse(panel.GoToPreviousConflict());
	}

	[TestMethod]
	public void Load_AMergeThatHoldsDecisions_ShowsThem()
	{
		var panel = new MergePanel();

		panel.Load(ThreeWayMerger.Merge(Base, Current, Incoming).DecideAll(MergeDecision.Theirs));

		Assert.AreEqual(Incoming, panel.ResultText);
		Assert.IsTrue(panel.IsResolved);
		Assert.AreEqual(MergeConflictState.Incoming, panel.GetState(panel.Result.Conflicts[0]));
	}

	[TestMethod]
	public void Load_ASecondMerge_ReplacesTheFirst_AndClearsTheUndoHistory()
	{
		MergePanel panel = CreatePanel();

		panel.Resolve(panel.Result.Conflicts[0], MergeResolution.AcceptCurrent);
		panel.Load("one\ntwo\n", "one\nTWO\n", "one\n2\n");

		Assert.AreEqual(1, panel.UnresolvedCount);
		Assert.IsFalse(panel.ResultEditor.Document.UndoStack.CanUndo);
		Assert.AreEqual("one\n<<<<<<< ours\nTWO\n=======\n2\n>>>>>>> theirs\n", panel.ResultText);
	}

	[TestMethod]
	public void ShowBase_TogglesTheBaseEditor()
	{
		MergePanel panel = CreatePanel();

		Assert.IsFalse(panel.ShowBase);

		panel.ShowBase = true;
		Assert.IsTrue(panel.ShowBase);

		panel.ShowBase = false;
		Assert.IsFalse(panel.ShowBase);
	}

	[TestMethod]
	public void Titles_StartWithTheNamesOfTheSides_AndTakeNewOnes()
	{
		var panel = new MergePanel();

		Assert.AreEqual("Incoming", panel.IncomingTitle);
		Assert.AreEqual("Current", panel.CurrentTitle);
		Assert.AreEqual("Base", panel.BaseTitle);
		Assert.AreEqual("Result", panel.ResultTitle);

		panel.IncomingTitle = "theirs.txt";
		panel.CurrentTitle = "ours.txt";
		panel.BaseTitle = "base.txt";
		panel.ResultTitle = "merged.txt";

		Assert.AreEqual("theirs.txt", panel.IncomingTitle);
		Assert.AreEqual("ours.txt", panel.CurrentTitle);
		Assert.AreEqual("base.txt", panel.BaseTitle);
		Assert.AreEqual("merged.txt", panel.ResultTitle);
	}

	[TestMethod]
	public void SyntaxHighlighting_SetsEveryEditorOfTheMergePanel_InOneCall()
	{
		var panel = new MergePanel();
		IHighlightingDefinition? definition = HighlightingManager.Instance.GetDefinition("C#");

		Assert.IsNotNull(definition);

		panel.SyntaxHighlighting = definition;

		Assert.AreSame(definition, panel.SyntaxHighlighting);
		Assert.AreSame(definition, panel.BaseEditor.SyntaxHighlighting);
		Assert.AreSame(definition, panel.CurrentEditor.SyntaxHighlighting);
		Assert.AreSame(definition, panel.IncomingEditor.SyntaxHighlighting);
		Assert.AreSame(definition, panel.ResultEditor.SyntaxHighlighting);

		panel.SyntaxHighlighting = null;

		Assert.IsNull(panel.ResultEditor.SyntaxHighlighting);
		Assert.IsNull(panel.IncomingEditor.SyntaxHighlighting);
	}

	[TestMethod]
	public void ConfigureEditors_RunsTheActionOnEveryEditorOnce()
	{
		var panel = new MergePanel();
		var seen = new List<object>();

		panel.ConfigureEditors(editor => seen.Add(editor));

		Assert.HasCount(4, seen);
		CollectionAssert.AreEquivalent(new object[] { panel.BaseEditor, panel.CurrentEditor, panel.IncomingEditor, panel.ResultEditor }, seen);
		Assert.Throws<ArgumentNullException>(() => panel.ConfigureEditors(null!));
	}

	[TestMethod]
	public void Arguments_OfNull_OrOfAnotherMerge_AreRejected()
	{
		MergePanel panel = CreatePanel();
		MergeSegment foreign = ThreeWayMerger.Merge("x\ny\n", "x\n1\n", "x\n2\n").Conflicts[0];

		Assert.Throws<ArgumentNullException>(() => panel.Load(null!));
		Assert.Throws<ArgumentNullException>(() => panel.Load(null!, Current, Incoming));
		Assert.Throws<ArgumentNullException>(() => panel.IncomingTitle = null!);
		Assert.Throws<ArgumentNullException>(() => panel.DiffTheme = null!);
		Assert.Throws<ArgumentNullException>(() => panel.Resolve(null!, MergeResolution.AcceptCurrent));
		Assert.Throws<ArgumentException>(() => panel.Resolve(foreign, MergeResolution.AcceptCurrent));
		Assert.Throws<ArgumentException>(() => panel.GetState(panel.Result.Segments[0]));
		Assert.Throws<ArgumentOutOfRangeException>(() => panel.Resolve(panel.Result.Conflicts[0], (MergeResolution)99));
	}

	[TestMethod]
	public void DiffTheme_CarriesTheConflictBrushes_AndRejectsNull()
	{
		DiffTheme theme = DiffTheme.Default;

		Assert.IsNotNull(theme.ConflictLineBrush);
		Assert.IsNotNull(theme.ResolvedLineBrush);

		Assert.Throws<ArgumentNullException>(() => theme with { ConflictLineBrush = null! });
		Assert.Throws<ArgumentNullException>(() => theme with { ResolvedLineBrush = null! });
	}

	[TestMethod]
	[DataRow(true, MergeConflictState.Current, "X\n")]
	[DataRow(false, MergeConflictState.Incoming, "P\n")]
	public void SideGutter_ClickOnTheLineOfAConflict_TakesThatSide(bool onCurrentSide, MergeConflictState state, string lines)
	{
		MergePanel panel = CreatePanel();

		using HostWindow host = TestHost.ShowInHostWindow(panel);

		var editor = onCurrentSide ? panel.CurrentEditor : panel.IncomingEditor;
		TextView textView = editor.TextArea.TextView;

		Assert.IsNotEmpty(textView.VisualLines);

		MergeConflictMargin margin = editor.TextArea.LeftMargins.OfType<MergeConflictMargin>().Single();
		VisualLine line = textView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);

		Assert.IsTrue(margin.TryHandleClickAt(new Point(2.0, line.VisualTop - textView.VerticalOffset + 2.0)));
		Assert.AreEqual(state, panel.GetState(panel.Result.Conflicts[0]));
		Assert.AreEqual("a\n" + lines + "c\n" + SecondMarkers + "e\n", panel.ResultText);
	}
}
