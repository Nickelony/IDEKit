using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Output;

/// <summary>Names the place that a link in the text of an output leads to.</summary>
public abstract record OutputLinkTarget
{
	private protected OutputLinkTarget() { }
}

/// <summary>A file, with the line and character the output named.</summary>
/// <param name="DocumentUri">The file, which exists when the scanner returns it.</param>
/// <param name="Position">
/// The zero-based line and character, or <see langword="null"/> when the output named none. A host moves the caret
/// of a <see cref="CodeEditor"/> with <c>MoveCaret(Position.Line + 1, Position.Character + 1)</c>.
/// </param>
public sealed record OutputFileTarget(DocumentUri DocumentUri, TextPosition? Position) : OutputLinkTarget;

/// <summary>A web address.</summary>
/// <param name="Address">
/// The absolute address. The scanner returns only <c>http</c> and <c>https</c> addresses; a host that builds one itself
/// checks the scheme before it opens it.
/// </param>
public sealed record OutputWebTarget(Uri Address) : OutputLinkTarget;
