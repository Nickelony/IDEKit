namespace Nickelony.Toolkit.FileOperations;

/// <summary>How serious a problem with a file operation is.</summary>
public enum FileOperationIssueSeverity
{
	/// <summary>The operation cannot run.</summary>
	Error = 0,

	/// <summary>The operation can run, and the user sees the message.</summary>
	Warning = 1,
}
