using Nickelony.CodeKit.Editor;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;

#endif

/// <summary>Finds the editor contract of the control that owns a text area.</summary>
internal static class TextAreaEditorResolver
{
	/// <summary>Gets the editor contract of the <see cref="TextEditor"/> that holds a text area.</summary>
	/// <param name="textArea">The text area of an editor.</param>
	/// <returns>The adapter of the editor that holds <paramref name="textArea"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="textArea"/> belongs to no <see cref="TextEditor"/>.</exception>
	internal static CodeEditor Resolve(TextArea textArea)
	{
		return textArea.GetService(typeof(TextEditor)) is TextEditor editor
			? editor.GetCodeEditor()
			: throw new ArgumentException("The text area belongs to no TextEditor, so it has no editor contract.", nameof(textArea));
	}
}
