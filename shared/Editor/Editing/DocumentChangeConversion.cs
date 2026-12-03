using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif // AVALONIA

/// <summary>Converts a change of an editor's document to the changes of the text model.</summary>
public static class DocumentChangeConversion
{
	// A typed run or a pasted word is short, so a longer insertion states no word characters without its text being read.
	private const int MaxWordCharacterScanCharacters = 64;

	/// <summary>
	/// Converts a document change to the replacements it holds, each addressing the text as the ones before it left it.
	/// </summary>
	/// <param name="change">The change a document raised, or one that a document version replays.</param>
	/// <returns>
	/// The replacements in order: one for a plain replacement, and one per entry of the offset change map for a batch
	/// that was applied as one change.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A plain replacement states <see cref="TextChange.InsertsWordCharacters"/> from its inserted text
	/// when that text is short. The entries of a batch do not carry their text, so they state <see langword="false"/>.
	/// </remarks>
	public static IReadOnlyList<TextChange> ToTextChanges(TextChangeEventArgs change)
	{
		ArgumentNullException.ThrowIfNull(change);

		if (change is not DocumentChangeEventArgs { OffsetChangeMap.Count: not 1 } batch)
			return [Replacement(offset: change.Offset, removalLength: change.RemovalLength, insertionLength: change.InsertionLength, change)];

		var changes = new TextChange[batch.OffsetChangeMap.Count];

		for (int index = 0; index < changes.Length; index++)
		{
			OffsetChangeMapEntry entry = batch.OffsetChangeMap[index];
			changes[index] = new TextChange(entry.Offset, entry.RemovalLength, entry.InsertionLength);
		}

		return changes;
	}

	private static TextChange Replacement(int offset, int removalLength, int insertionLength, TextChangeEventArgs change)
	{
		if (insertionLength is 0 or > MaxWordCharacterScanCharacters)
			return new TextChange(offset, removalLength, insertionLength);

		return TextChange.FromInsertedText(offset, removalLength, change.InsertedText.Text);
	}
}
