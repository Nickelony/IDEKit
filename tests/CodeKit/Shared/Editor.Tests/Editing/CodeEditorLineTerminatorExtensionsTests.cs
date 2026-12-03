using Nickelony.CodeKit.Editor.Editing;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorLineTerminatorExtensionsTests
{
	private const string Lines = "function f()\n    if x then\n        print(1)\n    end\nend\n";

	private static string With(string terminator) => Lines.Replace("\n", terminator, StringComparison.Ordinal);

	private static TextEditor CreateEditor(string text)
	{
		TextEditor editor = TestHost.CreateEditor(text);
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	private static string TerminatorOf(LineTerminatorStyle style)
	{
		return style switch
		{
			LineTerminatorStyle.Lf => "\n",
			LineTerminatorStyle.CrLf => "\r\n",
			_ => "\r",
		};
	}

	[TestMethod]
	[DataRow("\n", LineTerminatorStyle.CrLf)]
	[DataRow("\n", LineTerminatorStyle.Cr)]
	[DataRow("\r\n", LineTerminatorStyle.Lf)]
	[DataRow("\r\n", LineTerminatorStyle.Cr)]
	[DataRow("\r", LineTerminatorStyle.Lf)]
	[DataRow("\r", LineTerminatorStyle.CrLf)]
	public void ConvertLineTerminators_ReplacesEveryTerminatorAndNothingElse(string from, LineTerminatorStyle to)
	{
		TextEditor editor = CreateEditor(With(from));

		bool changed = editor.GetCodeEditor().ConvertLineTerminators(to);

		Assert.IsTrue(changed);
		Assert.AreEqual(With(TerminatorOf(to)), editor.Text);
	}

	[TestMethod]
	public void ConvertLineTerminators_MixedText_BecomesOneStyle()
	{
		TextEditor editor = CreateEditor("a\nb\r\nc\rd\r\n\ne");

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual("a\nb\nc\nd\n\ne", editor.Text);
		Assert.AreEqual(LineTerminatorStyle.Lf, LineTerminatorDetector.Detect(editor.Text));
	}

	[TestMethod]
	public void ConvertLineTerminators_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor("a\r\nb\nc\rd\r\n");

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		editor.Document.UndoStack.Undo();

		Assert.AreEqual("a\r\nb\nc\rd\r\n", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);

		editor.Document.UndoStack.Redo();

		Assert.AreEqual("a\nb\nc\nd\n", editor.Text);
	}

	[TestMethod]
	public void ConvertLineTerminators_RaisesOneChange_AndAnOffsetChangeEntryPerReplacedTerminatorThatNamesOnlyThatTerminator()
	{
		TextEditor editor = CreateEditor("a\r\nb\nc\r\nd\r\ne");
		var entries = new List<(int Offset, int Removed, int Inserted)>();
		int changeCount = 0;

		editor.Document.Changed += (_, e) =>
		{
			changeCount++;
			entries.AddRange(e.OffsetChangeMap.Select(entry => (entry.Offset, entry.RemovalLength, entry.InsertionLength)));
		};

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual("a\nb\nc\nd\ne", editor.Text);
		Assert.AreEqual(1, changeCount);

		// The entries run from the highest offset to the lowest, and the LF at offset 4 is not among them.
		Assert.AreSequenceEqual([(9, 2, 1), (6, 2, 1), (1, 2, 1)], entries);
	}

	[TestMethod]
	public void ConvertLineTerminators_AnchorsInTheContentFollowTheirText()
	{
		const string text = "alpha\r\nbeta\r\ngamma\r\ndelta";

		TextEditor editor = CreateEditor(text);
		string[] markers = ["alpha", "beta", "gamma", "delta"];

		TextAnchor[] anchors = [.. markers.Select(marker => editor.Document.CreateAnchor(text.IndexOf(marker, StringComparison.Ordinal)))];

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		for (int index = 0; index < markers.Length; index++)
			Assert.AreEqual(editor.Text.IndexOf(markers[index], StringComparison.Ordinal), anchors[index].Offset, markers[index]);
	}

	[TestMethod]
	[DataRow(0, DisplayName = "AtTheStartOfTheText")]
	[DataRow(3, DisplayName = "InsideALine")]
	[DataRow(5, DisplayName = "AtTheEndOfALine")]
	[DataRow(7, DisplayName = "AtTheStartOfALine")]
	[DataRow(11, DisplayName = "AtTheEndOfASecondLine")]
	[DataRow(13, DisplayName = "AtTheStartOfTheLastLine")]
	[DataRow(18, DisplayName = "AtTheEndOfTheText")]
	public void ConvertLineTerminators_KeepsTheCaretOnItsText(int caret)
	{
		const string text = "alpha\r\nbeta\r\ngamma";
		TextEditor editor = CreateEditor(text);

		editor.CaretOffset = caret;

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		// The text before the caret is the same text with the new terminators.
		Assert.AreEqual(text[..caret].Replace("\r\n", "\n", StringComparison.Ordinal), editor.Text[..editor.CaretOffset]);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void ConvertLineTerminators_KeepsASelectionOnItsText()
	{
		const string text = "alpha\r\nbeta\r\ngamma\r\ndelta";
		TextEditor editor = CreateEditor(text);

		// From the middle of "alpha" to the middle of "gamma".
		int start = text.IndexOf("pha", StringComparison.Ordinal);
		int end = text.IndexOf("mma", StringComparison.Ordinal);

		editor.Select(start, end - start);

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual("pha\nbeta\nga", editor.SelectedText);
	}

	[TestMethod]
	public void ConvertLineTerminators_SelectedWholeLines_StayWholeLines()
	{
		const string text = "alpha\r\nbeta\r\ngamma\r\ndelta";
		TextEditor editor = CreateEditor(text);

		// The second and third line, with the terminator of the third.
		int start = text.IndexOf("beta", StringComparison.Ordinal);
		int end = text.IndexOf("delta", StringComparison.Ordinal);

		editor.Select(start, end - start);

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual("beta\ngamma\n", editor.SelectedText);
	}

	[TestMethod]
	public void ConvertLineTerminators_SelectAll_KeepsEverythingSelected()
	{
		TextEditor editor = CreateEditor(With("\r\n"));

		editor.SelectAll();

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual(editor.Text, editor.SelectedText);
	}

	[TestMethod]
	public void ConvertLineTerminators_RectangleSelection_StaysARectangle()
	{
		TextEditor editor = CreateEditor("alpha\r\nbeta\r\ngamma\r\n");
		TextArea textArea = editor.TextArea;

		textArea.Selection = new RectangleSelection(textArea, new TextViewPosition(1, 2), new TextViewPosition(3, 4));

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual("alpha\nbeta\ngamma\n", editor.Text);
		Assert.IsInstanceOfType<RectangleSelection>(textArea.Selection);
		Assert.AreEqual(1, textArea.Selection.StartPosition.Line);
		Assert.AreEqual(2, textArea.Selection.StartPosition.Column);
		Assert.AreEqual(3, textArea.Selection.EndPosition.Line);
		Assert.AreEqual(4, textArea.Selection.EndPosition.Column);
	}

	[TestMethod]
	public void ConvertLineTerminators_NoChange_LeavesTheDocumentTheUndoStackAndTheSelectionUntouched()
	{
		TextEditor editor = CreateEditor("a\nb\nc\n");
		int changeCount = 0;

		editor.Select(1, 3);
		editor.Document.Changed += (_, _) => changeCount++;

		bool changed = editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.IsFalse(changed);
		Assert.AreEqual("a\nb\nc\n", editor.Text);
		Assert.AreEqual(0, changeCount);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.AreEqual(1, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
	}

	[TestMethod]
	[DataRow("", DisplayName = "Empty")]
	[DataRow("one line", DisplayName = "OneLineWithoutATerminator")]
	public void ConvertLineTerminators_TextWithoutATerminator_ChangesNothing(string text)
	{
		TextEditor editor = CreateEditor(text);

		bool changed = editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.CrLf);

		Assert.IsFalse(changed);
		Assert.AreEqual(text, editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	[DataRow(LineTerminatorStyle.Mixed)]
	[DataRow(LineTerminatorStyle.None)]
	public void ConvertLineTerminators_StyleThatNamesNoSingleTerminator_ThrowsAndChangesNothing(LineTerminatorStyle style)
	{
		TextEditor editor = CreateEditor("a\r\nb\n");

		Assert.ThrowsExactly<ArgumentException>(() => editor.GetCodeEditor().ConvertLineTerminators(style));

		Assert.AreEqual("a\r\nb\n", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ConvertLineTerminators_NullEditor_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorLineTerminatorExtensions.ConvertLineTerminators(null!, LineTerminatorStyle.Lf));

	[TestMethod]
	public void ConvertLineTerminators_EditorWithoutDocument_Throws()
	{
		var editor = new TextEditor { Document = null };
		Assert.ThrowsExactly<InvalidOperationException>(() => editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf));
	}

	[TestMethod]
	public void ConvertLineTerminators_WithFakeEditTarget_AppliesOneBatchAndPublishesTheEditorDocument()
	{
		TextEditor editor = CreateEditor("a\r\nb\r\nc\r\n");
		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf, target);

		Assert.AreEqual("a\nb\nc\n", editor.Text);
		Assert.AreEqual(editor.Text, target.Text);
		Assert.HasCount(3, target.Operations);
	}

	[TestMethod]
	public void ConvertLineTerminators_TargetWithOtherContent_ThrowsAndLeavesTheDocument()
	{
		TextEditor editor = CreateEditor("a\r\nb\r\n");
		var target = new RecordingEditTarget("other");

		Assert.ThrowsExactly<InvalidOperationException>(() => editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf, target));

		Assert.AreEqual("a\r\nb\r\n", editor.Text);
		Assert.AreEqual(0, target.ApplyCalls);
	}

	[TestMethod]
	public void ConvertLineTerminators_ScrolledEditor_KeepsTheScrollPosition()
	{
		TextEditor editor = TestHost.CreateEditor(string.Join("\r\n", Enumerable.Range(1, 200).Select(i => "line " + i)));

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.Document.UndoStack.ClearAll();

		EditorViewTestHelpers.ScrollAwayFromOrigin(editor);

		Vector scrollBefore = editor.TextArea.TextView.ScrollOffset;

		// Premise: the vertical scroll offset must be genuinely nonzero, or the preservation assertion would be vacuous.
		Assert.IsGreaterThan(0.0, scrollBefore.Y);

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		Assert.AreEqual(scrollBefore.Y, editor.TextArea.TextView.ScrollOffset.Y, 1.0);
		Assert.StartsWith("line 1\nline 2\n", editor.Text);
	}

	[TestMethod]
	public void ConvertLineTerminators_OfThousandsOfLines_RaisesOneChange()
	{
		(int changeCount, IReadOnlyList<int> marked) = ConvertAndTrack(32_000);

		Assert.AreEqual(1, changeCount);
		Assert.IsEmpty(marked, "The line terminators are normalized before the change markers compare the lines.");
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void ConvertLineTerminators_OfThousandsOfLines_ScalesWithTheLineCount()
	{
		const int lineCount = 32_000;

		// Eight times the lines cost about eight times the time; a conversion or a tracker that grows with the square of the lines
		// costs sixty-four times.
		TestMeasurements.AssertScalingBound(
			smallerWorkload: () => ConvertAndTrack(lineCount / 8),
			largerWorkload: () => ConvertAndTrack(lineCount),
			failureMessageFormat: "The conversion of " + lineCount + " lines took {0}, against {1} for an eighth of them.",
			maximumFactor: 20
		);
	}

	private static (int ChangeCount, IReadOnlyList<int> Marked) ConvertAndTrack(int lineCount)
	{
		string text = string.Join("\r\n", Enumerable.Range(1, lineCount).Select(i => "line " + i));
		TextEditor editor = CreateEditor(text);

		var tracker = new UnsavedChangesTracker(() => editor.Document);
		int changeCount = 0;

		tracker.SetSavedText(text);

		// The first read attaches the tracker to the document.
		Assert.IsEmpty(tracker.GetMarkedLineNumbers());

		editor.Document.Changed += (_, _) => changeCount++;

		editor.GetCodeEditor().ConvertLineTerminators(LineTerminatorStyle.Lf);

		return (changeCount, tracker.GetMarkedLineNumbers());
	}

	[TestMethod]
	[DataRow("\n", LineTerminatorStyle.CrLf)]
	[DataRow("\r\n", LineTerminatorStyle.Lf)]
	[DataRow("\r\n", LineTerminatorStyle.Cr)]
	public void EnterAfterAConversion_InsertsTheTerminatorOfTheNewStyle_InTheMiddleAndAtTheEnd(string from, LineTerminatorStyle to)
	{
		TextEditor editor = CreateEditor("one" + from + "two" + from + "three");
		string terminator = TerminatorOf(to);

		editor.GetCodeEditor().ConvertLineTerminators(to);

		// In the middle of the text the engine takes the terminator of the caret's line, and on the last line, that of the line before it.
		editor.CaretOffset = 1;
		editor.TextArea.PerformTextInput("\n");
		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("o" + terminator + "ne" + terminator + "two" + terminator + "three" + terminator, editor.Text);
		Assert.AreEqual(to, LineTerminatorDetector.Detect(editor.Text));
	}

	[TestMethod]
	public void EnterInTextWithoutAnyTerminator_InsertsThePlatformTerminator_WhateverStyleWasChosen()
	{
		TextEditor editor = CreateEditor("one line");

		// The conversion has no terminator to replace, so the engine falls back to Environment.NewLine for the first new line.
		Assert.IsFalse(
			editor.GetCodeEditor().ConvertLineTerminators(Environment.NewLine == "\n" ? LineTerminatorStyle.CrLf : LineTerminatorStyle.Lf)
		);

		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("one line" + Environment.NewLine, editor.Text);
	}

	// A style that differs from the platform's, so the test fails when the engine's terminator stays.
	private static LineTerminatorStyle OtherThanThePlatform => Environment.NewLine == "\n" ? LineTerminatorStyle.CrLf : LineTerminatorStyle.Lf;

	[TestMethod]
	public void UseLineTerminator_EnterInTextWithoutAnyTerminator_InsertsTheChosenTerminator()
	{
		TextEditor editor = CreateEditor("one line");
		LineTerminatorStyle style = OtherThanThePlatform;

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("one line" + TerminatorOf(style), editor.Text);
		Assert.AreEqual(editor.Text.Length, editor.CaretOffset);
	}

	[TestMethod]
	public void UseLineTerminator_EnterInAnEmptyDocument_InsertsTheChosenTerminator()
	{
		TextEditor editor = CreateEditor(string.Empty);
		LineTerminatorStyle style = OtherThanThePlatform;

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual(TerminatorOf(style), editor.Text);
		Assert.AreEqual(editor.Text.Length, editor.CaretOffset);
	}

	[TestMethod]
	public void UseLineTerminator_EnterAndItsReplacementAreOneUndoStep()
	{
		TextEditor editor = CreateEditor("one line");

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(OtherThanThePlatform);

		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("one line", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);

		editor.Document.UndoStack.Redo();

		Assert.AreEqual("one line" + TerminatorOf(OtherThanThePlatform), editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_ATextInputWithLineBreaks_TakesTheChosenTerminatorForEachOne()
	{
		TextEditor editor = CreateEditor("ab");
		LineTerminatorStyle style = OtherThanThePlatform;
		string terminator = TerminatorOf(style);

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.CaretOffset = 1;
		editor.TextArea.PerformTextInput("x\ny\nz");

		Assert.AreEqual($"ax{terminator}y{terminator}zb", editor.Text);
		Assert.AreEqual(editor.Text.Length - 1, editor.CaretOffset);
	}

	// Runs the engine's paste command with the text on the clipboard, and returns once the command and the conversion that follows it ran.
	private static void Paste(TextEditor editor, string text)
	{
#if AVALONIA
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TopLevel.GetTopLevel(editor)!.Clipboard!.SetTextAsync(text).GetAwaiter().GetResult();
		ApplicationCommands.Paste.Execute(null, editor.TextArea);
		DispatcherTestHelpers.PumpUntilIdle();
#else
		// The command raises DataObject.Pasting, normalizes the pasted line breaks to the terminator of the caret's line, and replaces the selection.
		TextArea textArea = editor.TextArea;

		textArea.RaiseEvent(new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText));

		string lineTerminator = TextUtilities.GetNewLineFromDocument(editor.Document, textArea.Caret.Line);

		textArea.Selection.ReplaceSelectionWithText(TextUtilities.NormalizeNewLines(text, lineTerminator));
		DispatcherTestHelpers.PumpUntilIdle();
#endif // AVALONIA
	}

	[TestMethod]
	public void UseLineTerminator_APasteWithLineBreaks_TakesTheChosenTerminatorForEachOne()
	{
		TextEditor editor = CreateEditor("ab");
		LineTerminatorStyle style = OtherThanThePlatform;
		string terminator = TerminatorOf(style);

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.CaretOffset = 1;
		Paste(editor, "x\ny\nz");

		Assert.AreEqual($"ax{terminator}y{terminator}zb", editor.Text);
		Assert.AreEqual(editor.Text.Length - 1, editor.CaretOffset);
	}

	[TestMethod]
	public void UseLineTerminator_APasteAndItsReplacementAreOneUndoStep()
	{
		TextEditor editor = CreateEditor("ab");

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(OtherThanThePlatform);

		editor.CaretOffset = 1;
		Paste(editor, "x\ny");
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("ab", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);

		editor.Document.UndoStack.Redo();

		Assert.AreEqual("ax" + TerminatorOf(OtherThanThePlatform) + "yb", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_APasteOverASelection_ReplacesTheSelectionWithTheChosenTerminators()
	{
		TextEditor editor = CreateEditor("abc");
		LineTerminatorStyle style = OtherThanThePlatform;

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.Select(1, 1);
		Paste(editor, "x\ny");

		Assert.AreEqual("ax" + TerminatorOf(style) + "yc", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_APasteWithoutLineBreaks_ChangesNothing()
	{
		TextEditor editor = CreateEditor("ab");

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(OtherThanThePlatform);

		editor.CaretOffset = 1;
		Paste(editor, "xyz");

		Assert.AreEqual("axyzb", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_APasteIntoTextThatHasATerminator_KeepsTheTerminatorOfTheCaretLine()
	{
		TextEditor editor = CreateEditor("a\r\nb");

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(LineTerminatorStyle.Lf);

		editor.CaretOffset = editor.Text.Length;
		Paste(editor, "x\ny");

		Assert.AreEqual("a\r\nbx\r\ny", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_DisposingTheChoice_LeavesThePlatformTerminatorForAPaste()
	{
		TextEditor editor = CreateEditor("ab");
		IDisposable choice = editor.GetCodeEditor().UseLineTerminator(OtherThanThePlatform);

		choice.Dispose();

		editor.CaretOffset = 1;
		Paste(editor, "x\ny");

		Assert.AreEqual("ax" + Environment.NewLine + "yb", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_EnterOverASelection_ReplacesTheSelectionWithTheChosenTerminator()
	{
		TextEditor editor = CreateEditor("abc");
		LineTerminatorStyle style = OtherThanThePlatform;

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.Select(0, 3);
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual(TerminatorOf(style), editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_TextThatHasATerminator_KeepsTheTerminatorOfTheCaretLine()
	{
		TextEditor editor = CreateEditor("a\r\nb");

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(LineTerminatorStyle.Lf);

		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("a\r\nb\r\n", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_DuplicatingTheLineOfATextWithoutATerminator_UsesTheChosenTerminator()
	{
		TextEditor editor = CreateEditor("one line");
		LineTerminatorStyle style = OtherThanThePlatform;

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(style);

		editor.CaretOffset = 3;

		Assert.IsTrue(editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DuplicateLinesDown));
		Assert.AreEqual("one line" + TerminatorOf(style) + "one line", editor.Text);
	}

	[TestMethod]
	public void ApplyLineEdit_DuplicatingTheLineOfATextWithoutAChoice_UsesThePlatformTerminator()
	{
		TextEditor editor = CreateEditor("one line");

		editor.CaretOffset = 3;

		Assert.IsTrue(editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DuplicateLinesDown));
		Assert.AreEqual("one line" + Environment.NewLine + "one line", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_PlainTextInput_ChangesNothing()
	{
		TextEditor editor = CreateEditor("ab");

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(OtherThanThePlatform);

		editor.CaretOffset = 1;
		editor.TextArea.PerformTextInput("xyz");

		Assert.AreEqual("axyzb", editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_DisposingTheChoice_LeavesTheEngineTerminator()
	{
		TextEditor editor = CreateEditor("one line");
		IDisposable choice = editor.GetCodeEditor().UseLineTerminator(OtherThanThePlatform);

		choice.Dispose();
		choice.Dispose();

		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("one line" + Environment.NewLine, editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_ASecondCallForTheEditor_ReplacesTheFirst()
	{
		TextEditor editor = CreateEditor("one line");
		LineTerminatorStyle style = OtherThanThePlatform;

		IDisposable first = editor.GetCodeEditor().UseLineTerminator(LineTerminatorStyle.Cr);

		using IDisposable second = editor.GetCodeEditor().UseLineTerminator(style);

		editor.CaretOffset = editor.Text.Length;
		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("one line" + TerminatorOf(style), editor.Text);

		// Ending the replaced choice does not end the current one.
		first.Dispose();
		editor.Document.UndoStack.ClearAll();

		editor.Document.Text = "again";
		editor.CaretOffset = editor.Text.Length;

		editor.TextArea.PerformTextInput("\n");

		Assert.AreEqual("again" + TerminatorOf(style), editor.Text);
	}

	[TestMethod]
	public void UseLineTerminator_ChoiceOfNoSingleTerminator_Throws()
	{
		TextEditor editor = CreateEditor("a");

		Assert.ThrowsExactly<ArgumentException>(() => editor.GetCodeEditor().UseLineTerminator(LineTerminatorStyle.Mixed));
		Assert.ThrowsExactly<ArgumentException>(() => editor.GetCodeEditor().UseLineTerminator(LineTerminatorStyle.None));
	}

	[TestMethod]
	public void UseLineTerminator_NullEditor_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => ((TextEditor)null!).GetCodeEditor().UseLineTerminator(LineTerminatorStyle.Lf));
}
