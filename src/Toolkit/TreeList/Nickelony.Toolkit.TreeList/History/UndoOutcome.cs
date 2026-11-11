namespace Nickelony.Toolkit.TreeList;

/// <summary>How an undo or a redo ended.</summary>
public enum UndoOutcome
{
	/// <summary>No undo ended; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The entry was reverted or done again.</summary>
	Applied = 1,

	/// <summary>No entry was waiting.</summary>
	NothingToApply = 2,

	/// <summary>The entry refused, because the state it needs changed; it is dropped from the history.</summary>
	Refused = 3,

	/// <summary>The entry threw; it is dropped from the history.</summary>
	Failed = 4,

	/// <summary>The caller canceled the undo.</summary>
	Canceled = 5,
}
