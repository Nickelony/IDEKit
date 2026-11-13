using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor;

/// <summary>Describes the replacements of one change to the text of a <see cref="CodeEditor"/>.</summary>
/// <remarks>
/// A change that an edit applied as one batch holds one replacement for each operation of the batch, and each replacement addresses the text
/// as the ones before it left it.
/// </remarks>
public sealed class TextEditedEventArgs : EventArgs
{
	/// <param name="changes">The replacements in the order they happened; the list holds at least one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	public TextEditedEventArgs(IReadOnlyList<TextChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);
		Changes = changes;
	}

	/// <summary>The replacements in the order they happened.</summary>
	public IReadOnlyList<TextChange> Changes { get; }
}
