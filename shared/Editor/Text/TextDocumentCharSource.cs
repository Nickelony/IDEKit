using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using AvaloniaEdit.Document;
#else
using ICSharpCode.AvalonEdit.Document;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Text;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Text;

#endif

/// <summary>Adapts the live <see cref="TextDocument"/> to the character source the shared scanners read, without allocating or boxing.</summary>
/// <param name="document">The document to read.</param>
internal readonly struct TextDocumentCharSource(TextDocument document) : ITextCharSource
{
	/// <inheritdoc/>
	public int TextLength => document.TextLength;

	/// <inheritdoc/>
	public char GetCharAt(int offset) => document.GetCharAt(offset);
}
