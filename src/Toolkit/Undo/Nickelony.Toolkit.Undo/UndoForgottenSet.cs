namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The changes of a step that left alone which no step describes any more: the document still holds those of a done step,
/// and holds none of an undone one. An entry next to them would write over what it does not know.
/// </summary>
/// <remarks>
/// <para>
/// A history that forgets its own steps knows nothing of all their changes. An obsolete entry is another case: something
/// outside the history ended its change already, so only the other entries of its step leave one behind.
/// </para>
/// <para>
/// One author who names no places loses nothing to an obsolete step. Every step of a host that names none overlaps every
/// other one, which says nothing about the two, and one lost object must not end the undo of the whole list.
/// </para>
/// </remarks>
internal sealed class UndoForgottenSet
{
	private readonly UndoNode _step;
	private readonly bool _isObsolete;

	private readonly UndoNode? _all;
	private readonly UndoNode? _named;

	/// <param name="step">The step that left.</param>
	/// <param name="loss">Why it left.</param>
	internal UndoForgottenSet(UndoNode step, UndoLoss loss)
	{
		_step = step;
		_isObsolete = loss.Kind == UndoDropKind.Obsolete;

		_all = _isObsolete ? step.PartOf(change => !change.IsObsolete) : step;
		_named = _all?.PartOf(change => !change.Places.IsEverything);
	}

	/// <summary>Whether one of the changes came later than a change of another step at the same place.</summary>
	internal bool LieOver(UndoChange change, IReadOnlyList<string?> authors) => FindNextTo(change, authors)?.LiesOver(change) == true;

	/// <summary>
	/// Whether one of the changes came earlier than a change of another step at the same place of a history.
	/// </summary>
	internal bool LieUnder(UndoChange change, UndoStepList list, IReadOnlyList<string?> authors) =>
		FindNextTo(change, authors)?.LiesUnder(change, list) == true;

	/// <summary>Finds the changes whose places say something about a change of some authors.</summary>
	private UndoNode? FindNextTo(UndoChange change, IReadOnlyList<string?> authors)
	{
		if (!_isObsolete || _step.Authors.Count > 1 || !_step.Authors.SequenceEqual(authors))
			return _all;

		return change.Places.IsEverything ? null : _named;
	}
}
