using System.Runtime.CompilerServices;
#if AVALONIAEDIT
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia;

#else

namespace Nickelony.CodeKit.Editor.Wpf;

#endif

/// <summary>Gives a <see cref="TextEditor"/> of the engine the <see cref="CodeEditor"/> contract that the editor features take.</summary>
public static class TextEditorExtensions
{
	// The adapter lives as long as its control: the table keeps one adapter for each control, so the stamps of its edit target compare.
	private static readonly ConditionalWeakTable<TextEditor, TextEditorAdapter> s_adapters = [];

	/// <summary>Gets the adapter of an editor, which the first call creates and the later calls return.</summary>
	/// <param name="textEditor">The control to adapt.</param>
	/// <returns>
	/// The adapter, which is the <see cref="CodeEditor"/> of the control and exposes the control as <see cref="TextEditorAdapter.Engine"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call needs no particular thread, but the adapter it returns belongs to the thread of the control.
	/// </remarks>
	public static TextEditorAdapter GetCodeEditor(this TextEditor textEditor)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		return s_adapters.GetValue(textEditor, static editor => new TextEditorAdapter(editor));
	}
}
