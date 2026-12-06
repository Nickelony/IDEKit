namespace Nickelony.CodeKit.Text;

/// <summary>Provides the text that a document's file holds, and announces when that text changes.</summary>
/// <remarks>
/// A tracker of unsaved changes compares an editor's text with the saved text, so it follows
/// a source instead of being told after each save. A source that has no saved text yet reports <see langword="null"/>,
/// and the saved text is a snapshot, which never changes after it is returned.
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface ISavedTextSource
{
	/// <summary>
	/// The text that the file of the document holds, or <see langword="null"/> while it is not known.
	/// </summary>
	ITextSnapshot? SavedText { get; }

	/// <summary>Raised after <see cref="SavedText"/> changed, on the thread that changed it.</summary>
	event EventHandler? SavedTextChanged;
}
