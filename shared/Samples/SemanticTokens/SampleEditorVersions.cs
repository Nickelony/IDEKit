using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Remembers the version of an editor's change tracker at which the editor showed each text that a language
/// server received.
/// </summary>
/// <remarks>
/// The store numbers the texts it publishes, and the server states that number with its tokens. The controller moves
/// tokens through the typing since by the version of the change tracker, so it asks <see cref="Resolve"/>
/// for the version that goes with a store version.
/// </remarks>
internal sealed class SampleEditorVersions
{
	// The versions a late answer can still name; an older entry belongs to an answer the server superseded.
	private const int Capacity = 64;

	private readonly TextEditor _editor;
	private readonly ChangeTracker _changes;
	private readonly Dictionary<long, long> _versions = [];
	private readonly Queue<long> _order = [];

	/// <param name="editor">The editor whose text the server receives.</param>
	/// <param name="changes">The tracker of the changes of the editor's text.</param>
	internal SampleEditorVersions(TextEditor editor, ChangeTracker changes)
	{
		_editor = editor;
		_changes = changes;
	}

	/// <summary>
	/// Records the tracker version for a text the server received, when the editor still shows that text.
	/// </summary>
	/// <param name="storeVersion">The version the store gave the text.</param>
	/// <param name="text">The text the server received.</param>
	/// <remarks>
	/// An editor that was typed in since shows another text, and the tokens of the received text then wait
	/// for the next one.
	/// </remarks>
	internal void Note(long storeVersion, string text)
	{
		if (
			_editor.Document is not { } document
			|| document.TextLength != text.Length
			|| !string.Equals(document.Text, text, StringComparison.Ordinal)
		)
		{
			return;
		}

		if (_versions.TryAdd(storeVersion, _changes.Version))
			_order.Enqueue(storeVersion);
		else
			_versions[storeVersion] = _changes.Version;

		while (_order.Count > Capacity)
			_versions.Remove(_order.Dequeue());

		// No answer can map from a version older than the oldest one kept, so the tracker forgets the changes before it.
		_changes.DiscardBefore(_versions.Values.Min());
	}

	/// <summary>Returns the tracker version at which the editor showed the text of a store version.</summary>
	/// <param name="storeVersion">The version the store gave the text.</param>
	/// <returns>
	/// The tracker version, or <see langword="null"/> when the editor never showed that text to the server.
	/// </returns>
	internal long? Resolve(long storeVersion) => _versions.TryGetValue(storeVersion, out long version) ? version : null;
}
