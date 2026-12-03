#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the adapter that gives the editor contract over the control of the engine: the one adapter of a control,
/// what it reads of the document, the options it maps and the events it forwards.
/// </summary>
[STATestClass]
public sealed class TextEditorAdapterTests
{
	private static TextEditor CreateEditorWithoutDocument() => new() { Document = null };

	[TestMethod]
	public void GetCodeEditor_NullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => TextEditorExtensions.GetCodeEditor(null!));

	[TestMethod]
	public void GetCodeEditor_SameControl_ReturnsTheSameAdapter()
	{
		TextEditor editor = TestHost.CreateEditor("text");

		Assert.AreSame(editor.GetCodeEditor(), editor.GetCodeEditor());
		Assert.AreNotSame(editor.GetCodeEditor(), TestHost.CreateEditor("text").GetCodeEditor());
	}

	[TestMethod]
	public void Engine_IsTheControlTheAdapterWraps()
	{
		TextEditor editor = TestHost.CreateEditor("text");

		TextEditorAdapter adapter = editor.GetCodeEditor();

		Assert.AreSame(editor, adapter.Engine);
	}

	[TestMethod]
	public void Dispatcher_OnTheThreadOfTheControl_GrantsAccess()
	{
		IUiDispatcher dispatcher = TestHost.CreateEditor("text").GetCodeEditor().Dispatcher;
		Assert.IsTrue(dispatcher.CheckAccess());
	}

	[TestMethod]
	public void TextMembers_ReadTheDocument()
	{
		CodeEditor editor = TestHost.CreateEditor("one\r\ntwo").GetCodeEditor();

		Assert.IsTrue(editor.HasDocument);
		Assert.AreEqual("one\r\ntwo", editor.Text);
		Assert.AreEqual(8, editor.TextLength);
		Assert.AreEqual(2, editor.LineCount);
	}

	[TestMethod]
	public void TextMembers_WithoutADocument_ReadAnEmptyText()
	{
		CodeEditor editor = CreateEditorWithoutDocument().GetCodeEditor();

		Assert.IsFalse(editor.HasDocument);
		Assert.AreEqual(string.Empty, editor.Text);
		Assert.AreEqual(0, editor.TextLength);
		Assert.AreEqual(1, editor.LineCount);
		Assert.AreEqual(0, editor.GetLineLength(1));
	}

	[TestMethod]
	public void CaptureSnapshot_ThenAnEdit_KeepsTheTextOfTheMoment()
	{
		TextEditor control = TestHost.CreateEditor("before");
		CodeEditor editor = control.GetCodeEditor();

		ITextSnapshot snapshot = editor.CaptureSnapshot();

		control.Document.Insert(0, "x");

		Assert.AreEqual("before", snapshot.GetText(0, snapshot.TextLength));
		Assert.AreEqual("xbefore", editor.Text);
	}

	[TestMethod]
	public void CaptureSnapshot_WithoutADocument_Throws() =>
		Assert.ThrowsExactly<InvalidOperationException>(() => CreateEditorWithoutDocument().GetCodeEditor().CaptureSnapshot());

	[TestMethod]
	public void EditTarget_IsOneTargetForTheLifetimeOfTheControl()
	{
		TextEditor control = TestHost.CreateEditor("0123");
		CodeEditor editor = control.GetCodeEditor();

		ITextEditVersionTarget target = editor.EditTarget;

		Assert.AreSame(target, editor.EditTarget);

		long before = target.CaptureVersion();

		control.Document.Insert(1, "ab");

		Assert.AreNotEqual(before, target.CaptureVersion());
	}

	[TestMethod]
	public void CaretOffset_SetThenGet_MovesTheCaretAndKeepsTheSelection()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");
		CodeEditor editor = control.GetCodeEditor();

		editor.SetSelection(2, 3);
		editor.CaretOffset = 8;

		Assert.AreEqual(8, control.CaretOffset);
		Assert.AreEqual(8, editor.CaretOffset);
		Assert.AreEqual(new TextRange(2, 3), editor.Selection);
	}

	[TestMethod]
	public void CaretOffset_SetWithoutADocument_Throws() =>
		Assert.ThrowsExactly<InvalidOperationException>(() => CreateEditorWithoutDocument().GetCodeEditor().CaretOffset = 0);

	[TestMethod]
	public void Selection_NothingSelected_IsAnEmptyRangeAtTheCaret()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");

		control.CaretOffset = 4;

		Assert.AreEqual(new TextRange(4, 0), control.GetCodeEditor().Selection);
	}

	[TestMethod]
	public void SetSelection_PutsTheCaretAtTheEndOfTheRange()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");
		CodeEditor editor = control.GetCodeEditor();

		editor.SetSelection(2, 4);

		Assert.AreEqual(new TextRange(2, 4), editor.Selection);
		Assert.AreEqual(6, editor.CaretOffset);
		Assert.IsFalse(editor.IsRectangularSelection);
	}

	[TestMethod]
	public void Selection_CreatedBackward_IsTheOrderedRange()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");

		// A right-to-left drag anchors the selection at the offset after the one it ends at.
		control.TextArea.Selection = Selection.Create(control.TextArea, 5, 2);

		Assert.AreEqual(new TextRange(2, 3), control.GetCodeEditor().Selection);
	}

	[TestMethod]
	public void SetSelection_WithoutADocument_Throws() =>
		Assert.ThrowsExactly<InvalidOperationException>(() => CreateEditorWithoutDocument().GetCodeEditor().SetSelection(0, 0));

	[TestMethod]
	public void SetSelection_OutsideTheDocument_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TestHost.CreateEditor("abc").GetCodeEditor().SetSelection(2, 5));

	[TestMethod]
	public void Options_MapToTheOptionsOfTheControl()
	{
		TextEditor control = TestHost.CreateEditor("text");
		CodeEditor editor = control.GetCodeEditor();

		editor.InsertSpaces = true;
		editor.IndentationSize = 3;

		Assert.IsTrue(control.Options.ConvertTabsToSpaces);
		Assert.AreEqual(3, control.Options.IndentationSize);

		control.Options.ConvertTabsToSpaces = false;

		Assert.IsFalse(editor.InsertSpaces);
	}

	[TestMethod]
	public void UseLineTerminator_ChoosesTheStyleUntilTheSubscriptionIsDisposed()
	{
		CodeEditor editor = TestHost.CreateEditor("text").GetCodeEditor();

		Assert.IsNull(editor.ChosenLineTerminator);

		IDisposable subscription = editor.UseLineTerminator(LineTerminatorStyle.Lf);

		Assert.AreEqual(LineTerminatorStyle.Lf, editor.ChosenLineTerminator);

		subscription.Dispose();

		Assert.IsNull(editor.ChosenLineTerminator);
	}

	[TestMethod]
	public void FoldedRanges_WithoutFolding_AreEmpty() => Assert.IsEmpty(TestHost.CreateEditor("a\r\nb").GetCodeEditor().FoldedRanges);

	[TestMethod]
	public void VisibleLines_BeforeTheFirstLayout_AreUnknown() => Assert.IsNull(TestHost.CreateEditor("a\r\nb").GetCodeEditor().VisibleLines);

	[TestMethod]
	public void DocumentReplaced_AnotherDocument_IsRaisedWithTheAdapterAsSender()
	{
		TextEditor control = TestHost.CreateEditor("first");
		CodeEditor editor = control.GetCodeEditor();

		var senders = new List<object?>();

		editor.DocumentReplaced += (sender, _) => senders.Add(sender);

		control.Document = new TextDocument("second");

		Assert.AreSame(editor, Assert.ContainsSingle(senders));
	}

	[TestMethod]
	public void TextChanged_AnEdit_IsRaisedAndStopsAfterTheHandlerIsRemoved()
	{
		TextEditor control = TestHost.CreateEditor("text");
		CodeEditor editor = control.GetCodeEditor();

		int raised = 0;

		void Handle(object? sender, EventArgs e) => raised++;

		editor.TextChanged += Handle;
		control.Document.Insert(0, "a");

		Assert.AreEqual(1, raised);

		editor.TextChanged -= Handle;
		control.Document.Insert(0, "b");

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void TextEdited_AnEdit_ReportsTheReplacement()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");
		CodeEditor editor = control.GetCodeEditor();

		var changes = new List<TextChange>();

		editor.TextEdited += (_, e) => changes.AddRange(e.Changes);

		control.Document.Replace(2, 3, "ab");

		Assert.AreEqual(new TextChange(Offset: 2, RemovedLength: 3, InsertedLength: 2, InsertsWordCharacters: true), Assert.ContainsSingle(changes));
	}

	[TestMethod]
	public void TextEdited_AfterTheDocumentIsReplaced_FollowsTheNewDocumentOnly()
	{
		TextEditor control = TestHost.CreateEditor("old");
		CodeEditor editor = control.GetCodeEditor();

		TextDocument oldDocument = control.Document;
		int raised = 0;

		editor.TextEdited += (_, _) => raised++;
		control.Document = new TextDocument("new");

		oldDocument.Insert(0, "x");

		Assert.AreEqual(0, raised);

		control.Document.Insert(0, "y");

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void CaretMoved_TheCaretMoves_IsRaised()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");
		CodeEditor editor = control.GetCodeEditor();

		int raised = 0;

		editor.CaretMoved += (_, _) => raised++;
		control.CaretOffset = 5;

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void SelectionChanged_ASelectionIsMade_IsRaised()
	{
		TextEditor control = TestHost.CreateEditor("0123456789");
		CodeEditor editor = control.GetCodeEditor();

		int raised = 0;

		editor.SelectionChanged += (_, _) => raised++;
		control.Select(1, 3);

		Assert.IsGreaterThan(0, raised);
	}
}
