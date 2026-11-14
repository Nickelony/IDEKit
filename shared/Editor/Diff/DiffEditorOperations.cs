#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Element = Avalonia.Controls.Control;
#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Element = System.Windows.UIElement;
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

	// The icon takes the brush of EditorResourceKeys.DiffPanelActionIconBrush as the margin resolves it, so a switch of the theme variant repaints the
	// icon, and a brush that the host assigns to the margin replaces the reference.
	internal static void FollowActionIconBrush(LineStatusIconMarginBase margin)
	{
#if AVALONIAEDIT
		margin.Bind(LineStatusIconMarginBase.IconBrushProperty, margin.GetResourceObservable(EditorResourceKeys.DiffPanelActionIconBrush));
#else
		margin.SetResourceReference(LineStatusIconMarginBase.IconBrushProperty, EditorResourceKeys.DiffPanelActionIconBrush);
#endif // AVALONIAEDIT
	}

	// The text is replaced as a new document would be: the undo history is gone and the caret is at the start.
	internal static void ReplaceText(TextEditor editor, string text)
	{
		editor.Document.Text = text;
		editor.Document.UndoStack.ClearAll();
		editor.TextArea.Caret.Offset = 0;
	}

	internal static void SetVisible(Element element, bool isVisible) =>
#if AVALONIAEDIT
		element.IsVisible = isVisible;
#else
		element.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
#endif
}
