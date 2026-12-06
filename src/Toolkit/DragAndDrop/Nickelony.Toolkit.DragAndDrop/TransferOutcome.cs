namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>How a drop or another transfer ended.</summary>
/// <remarks>
/// The enum can grow as a drop learns another way to end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum TransferOutcome
{
	/// <summary>No transfer ended; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>Every item arrived.</summary>
	Completed = 1,

	/// <summary>Some items arrived and some did not.</summary>
	Partial = 2,

	/// <summary>
	/// The transfer did not happen and nothing failed: the caller or the user canceled it, or the target refused it or
	/// had nothing to move.
	/// </summary>
	Canceled = 3,

	/// <summary>The transfer failed before any item arrived.</summary>
	Failed = 4,

	/// <summary>
	/// Another application took the drop; only <see cref="TransferResult.Effect"/> is known, and a source deletes
	/// nothing because of a reported move.
	/// </summary>
	Reported = 5,
}
