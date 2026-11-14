using Nickelony.CodeKit.Editor.Indentation;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Indentation;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
public sealed class PasteReindentSubscriptionTests
{
	private static TextEditor CreateEditor(string text)
	{
		TextEditor editor = TestHost.CreateEditor(text);

		editor.Select(text.Length, 0);
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	// Runs the engine's paste command with the text on the clipboard, and returns once the command and the re-indentation that follows it ran.
	private static void Paste(TextEditor editor, string text)
	{
#if AVALONIAEDIT
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TopLevel.GetTopLevel(editor)!.Clipboard!.SetTextAsync(text).GetAwaiter().GetResult();
		ApplicationCommands.Paste.Execute(null, editor.TextArea);
		DispatcherTestHelpers.PumpUntilIdle();
#else
		// The command raises DataObject.Pasting, normalizes the pasted line breaks to the terminator of the caret's line, and replaces the selection.
		TextArea textArea = editor.TextArea;

		textArea.RaiseEvent(new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText));

		string newLine = TextUtilities.GetNewLineFromDocument(editor.Document, textArea.Caret.Line);

		textArea.Selection.ReplaceSelectionWithText(TextUtilities.NormalizeNewLines(text, newLine));
		DispatcherTestHelpers.PumpUntilIdle();
#endif // AVALONIAEDIT
	}

	[TestMethod]
	public void APasteOfABlock_MovesItToTheIndentationBeforeTheCaret()
	{
		TextEditor editor = CreateEditor("x\n    ");

		using var reindent = new PasteReindentSubscription(editor);

		Paste(editor, "if y then\n  z\nend");

		Assert.AreEqual("x\n    if y then\n      z\n    end", editor.Text);
		Assert.AreEqual(editor.Text.Length, editor.CaretOffset);
	}

	[TestMethod]
	public void APasteAndItsReindentationAreOneUndoStep()
	{
		TextEditor editor = CreateEditor("x\n    ");

		using var reindent = new PasteReindentSubscription(editor);

		Paste(editor, "a\n  b");
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("x\n    ", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void APasteOverASelection_ReplacesTheSelectionAndReindentsTheBlock()
	{
		TextEditor editor = CreateEditor("x\n    old");

		editor.Select(6, 3);

		using var reindent = new PasteReindentSubscription(editor);

		Paste(editor, "a\n  b");

		Assert.AreEqual("x\n    a\n    b", editor.Text);
	}

	[TestMethod]
	public void APasteOfOneLine_ChangesNothingElse()
	{
		TextEditor editor = CreateEditor("x\n    ");

		using var reindent = new PasteReindentSubscription(editor);

		Paste(editor, "abc");

		Assert.AreEqual("x\n    abc", editor.Text);
	}

	[TestMethod]
	public void WhenDisabled_APasteKeepsTheIndentationItBrought()
	{
		TextEditor editor = CreateEditor("x\n    ");

		using var reindent = new PasteReindentSubscription(editor) { IsEnabled = false };

		Paste(editor, "a\n  b");

		Assert.AreEqual("x\n    a\n  b", editor.Text);
	}

	[TestMethod]
	public void AfterTheHandlerIsDisposed_APasteKeepsTheIndentationItBrought()
	{
		TextEditor editor = CreateEditor("x\n    ");

		new PasteReindentSubscription(editor).Dispose();

		Paste(editor, "a\n  b");

		Assert.AreEqual("x\n    a\n  b", editor.Text);
	}

	[TestMethod]
	public void WithAPolicyThatKeepsTheLine_APasteIsLeftAlone()
	{
		TextEditor editor = CreateEditor("[[\n    ");

		using var reindent = new PasteReindentSubscription(editor, new KeepingPolicy());

		Paste(editor, "a\n  b");

		Assert.AreEqual("[[\n    a\n  b", editor.Text);
	}

	[TestMethod]
	public void ThePolicyAssignedLater_DecidesTheNextPaste()
	{
		TextEditor editor = CreateEditor("[[\n    ");

		using var reindent = new PasteReindentSubscription(editor, new KeepingPolicy());

		reindent.IndentationPolicy = null;
		Paste(editor, "a\n  b");

		Assert.AreEqual("[[\n    a\n    b", editor.Text);
	}

	[TestMethod]
	public void AfterTheDocumentIsReplaced_ThePasteIntoTheNewOneIsReindented()
	{
		TextEditor editor = CreateEditor("x");

		using var reindent = new PasteReindentSubscription(editor);

		editor.Document = new TextDocument("y\n    ");
		editor.Select(editor.Document.TextLength, 0);

		Paste(editor, "a\n  b");

		Assert.AreEqual("y\n    a\n    b", editor.Text);
	}

	[TestMethod]
	public void NullEditor_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new PasteReindentSubscription(null!));

	private sealed class KeepingPolicy : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => EnterAction.Keep;
	}
}
