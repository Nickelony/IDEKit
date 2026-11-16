#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.CharacterMarks;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Draws the invisible characters, the bidirectional controls and the no-break spaces of one editor as boxes
/// that a hover names.
/// </summary>
internal sealed class SampleCharacterMarks : IDisposable
{
	private readonly CharacterMarkRenderer _renderer;

	/// <param name="editor">The editor control whose text view shows the marks.</param>
	internal SampleCharacterMarks(TextEditor editor) => _renderer = new CharacterMarkRenderer(editor.TextArea);

	public void Dispose() => _renderer.Dispose();
}
