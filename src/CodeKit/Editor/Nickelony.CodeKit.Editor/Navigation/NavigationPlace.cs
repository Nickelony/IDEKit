using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// One place of a <see cref="NavigationHistory"/>: a caret and a selection in a document, which the changes of the text
/// carry along.
/// </summary>
internal sealed class NavigationPlace
{
	private int _selectionStart;
	private int _selectionEnd;

	private int? _preferredLineNumber;

	private NavigationPlace(DocumentUri documentUri, int caretOffset, int selectionStart, int selectionEnd, int? preferredLineNumber)
	{
		DocumentUri = documentUri;
		CaretOffset = caretOffset;

		_selectionStart = selectionStart;
		_selectionEnd = selectionEnd;
		_preferredLineNumber = preferredLineNumber;
	}

	/// <summary>The document the place is in, which a rename or a move replaces.</summary>
	internal DocumentUri DocumentUri { get; set; }

	internal int CaretOffset { get; private set; }

	internal TextRange Selection => TextRange.FromBounds(_selectionStart, _selectionEnd);

	/// <summary>
	/// Creates a place from a location, or returns <see langword="null"/> when the location names no document.
	/// </summary>
	internal static NavigationPlace? From(NavigationLocation location)
	{
		if (location.DocumentUri is not { } documentUri)
			return null;

		return new NavigationPlace(
			documentUri,
			caretOffset: Math.Max(0, location.CaretOffset),
			selectionStart: location.Selection.Offset,
			selectionEnd: location.Selection.EndOffset,
			preferredLineNumber: location.PreferredLineNumber
		);
	}

	internal NavigationPlace Clone() =>
		new(DocumentUri, CaretOffset, selectionStart: _selectionStart, selectionEnd: _selectionEnd, preferredLineNumber: _preferredLineNumber);

	/// <summary>
	/// Reads the place as a location; the scroll line survives only while no change has moved the place.
	/// </summary>
	internal NavigationLocation ToLocation() => new(DocumentUri, CaretOffset, Selection, PreferredLineNumber: _preferredLineNumber);

	/// <summary>Moves the place through one change of the text of its document.</summary>
	internal void Map(TextChange change)
	{
		int caretOffset = MapOffset(CaretOffset, change);
		int selectionStart = MapOffset(_selectionStart, change);
		int selectionEnd = MapOffset(_selectionEnd, change);

		if (caretOffset != CaretOffset || selectionStart != _selectionStart || selectionEnd != _selectionEnd)
			_preferredLineNumber = null;

		CaretOffset = caretOffset;

		_selectionStart = selectionStart;
		_selectionEnd = selectionEnd;
	}

	/// <summary>
	/// Determines whether two places hold the same caret and selection, whatever document the host's policy says
	/// they are in.
	/// </summary>
	internal bool IsSameAs(NavigationPlace other, DocumentUriComparer documents)
	{
		return CaretOffset == other.CaretOffset
			&& _selectionStart == other._selectionStart
			&& _selectionEnd == other._selectionEnd
			&& documents.Equals(DocumentUri, other.DocumentUri);
	}

	// An offset inside the replaced text, or at either end of it, lands after the inserted text. Text typed at a place goes before the place,
	// so the place stays on the text that followed it, and text that a change removed around it leaves the place where the new text ends.
	private static int MapOffset(int offset, TextChange change)
	{
		int removedEnd = change.Offset + change.RemovedLength;

		if (offset < change.Offset)
			return offset;

		if (offset > removedEnd)
			return offset + change.InsertedLength - change.RemovedLength;

		return change.Offset + change.InsertedLength;
	}
}
