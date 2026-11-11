namespace Nickelony.Toolkit.TreeList;

/// <summary>One problem with the name typed in the inline box.</summary>
/// <param name="Severity">Whether the name can still be committed.</param>
/// <param name="Message">What the user reads beside the box.</param>
public sealed record TreeListEditIssue(TreeListEditSeverity Severity, string Message);
