namespace Nickelony.Toolkit.FileOperations;

/// <summary>One issue with a requested file operation, such as a name that the file system refuses.</summary>
/// <param name="Severity">Whether the operation can still run.</param>
/// <param name="Message">What the user reads.</param>
public sealed record FileOperationIssue(FileOperationSeverity Severity, string Message);
