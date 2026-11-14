#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>The editor and element setup that <see cref="DiffPanel"/> and <see cref="MergePanel"/> share.</summary>
internal static class DiffEditorOperations
{
	internal static void Configure(TextEditor editor, bool isReadOnly)
	{
		editor.Document = new TextDocument();
		editor.IsReadOnly = isReadOnly;
		editor.ShowLineNumbers = true;

		EditorSurface.ApplyStyle(editor);
	}

	// The text is replaced as a new document would be: the undo history is gone and the caret is at the start.
	internal static void ReplaceText(TextEditor editor, string text)
	{
		editor.Document.Text = text;
		editor.Document.UndoStack.ClearAll();
		editor.TextArea.Caret.Offset = 0;
	}
}

