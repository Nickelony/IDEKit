namespace Nickelony.Toolkit.FileOperations;

/// <summary>How a file operation ended.</summary>
/// <remarks>
/// The enum can grow as an operation learns another way to end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum FileOperationOutcome
{
	/// <summary>No operation ended; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>Every step ran.</summary>
	Completed = 1,

	/// <summary>Some steps ran and then one failed, was refused or was canceled.</summary>
	Partial = 2,

	/// <summary>The caller canceled the operation before a step ran.</summary>
	Canceled = 3,

	/// <summary>The first step failed.</summary>
	Failed = 4,

	/// <summary>The plan was refused, or a participant refused the first step.</summary>
	Refused = 5,
}
