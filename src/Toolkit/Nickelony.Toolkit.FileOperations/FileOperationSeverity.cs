namespace Nickelony.Toolkit.FileOperations;

/// <summary>How serious an issue with a file operation is.</summary>
/// <remarks>
/// The set is closed because an issue either stops the operation or only tells the user, so a <see langword="switch"/>
/// over it needs no default branch.
/// </remarks>
public enum FileOperationSeverity
{
	/// <summary>The operation cannot run.</summary>
	Error = 0,

	/// <summary>The operation can run, and the user sees the message.</summary>
	Warning = 1,
}
