#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit;
#else
using System.Windows;
using ICSharpCode.AvalonEdit;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

#endif // AVALONIAEDIT

/// <summary>Gives a text editor the look of the editor theme: its background, text, selection, line numbers, current line and links.</summary>
/// <remarks>
/// <para>
/// The engine colors its editor from the colors of the system, and a theme style that ships in another assembly reaches an engine
/// type only when the code that creates the editor applies it. <see cref="ApplyStyle"/> does that for the editor, its text area and its text view,
/// so the keys of <see cref="EditorResourceKeys"/> that start with the name of this class reach the editor and follow a switch of the theme variant.
/// </para>
/// <para>
/// A property that the host sets on the editor, its text area or its text view outranks the style.
/// </para>
/// </remarks>
public static class EditorSurface
{
	/// <summary>Applies the style of the editor theme to an editor, its text area and its text view.</summary>
	/// <param name="editor">The editor to style; the call has no effect on an editor that was styled already.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public static void ApplyStyle(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

#if AVALONIAEDIT
		AddStyleClass(editor);
		AddStyleClass(editor.TextArea);
		AddStyleClass(editor.TextArea.TextView);
#else
		editor.SetResourceReference(FrameworkElement.StyleProperty, EditorResourceKeys.EditorSurfaceStyle);
		editor.TextArea.SetResourceReference(FrameworkElement.StyleProperty, EditorResourceKeys.EditorSurfaceTextAreaStyle);
		editor.TextArea.TextView.SetResourceReference(FrameworkElement.StyleProperty, EditorResourceKeys.EditorSurfaceTextViewStyle);
#endif // AVALONIAEDIT
	}

#if AVALONIAEDIT
	private static void AddStyleClass(StyledElement element)
	{
		if (!element.Classes.Contains(EditorResourceKeys.EditorSurfaceStyleClass))
			element.Classes.Add(EditorResourceKeys.EditorSurfaceStyleClass);
	}
#endif // AVALONIAEDIT
}
