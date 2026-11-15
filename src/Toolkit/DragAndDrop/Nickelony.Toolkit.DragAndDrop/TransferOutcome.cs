namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>How a drop or another transfer ended.</summary>
public enum TransferOutcome
{
	/// <summary>No transfer ended; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>Every item arrived.</summary>
	Completed = 1,

	/// <summary>Some items arrived and some did not.</summary>
	Partial = 2,

	/// <summary>The transfer was canceled before any item arrived.</summary>
	Canceled = 3,

	/// <summary>The transfer failed before any item arrived.</summary>
	Failed = 4,
}
