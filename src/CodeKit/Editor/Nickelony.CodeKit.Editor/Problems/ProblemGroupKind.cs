namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Names the property of a problem that a group of the tracker shares.</summary>
/// <remarks>
/// The enum can grow as a problem gains another property to group by, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum ProblemGroupKind
{
	/// <summary>The tool that reported the problems.</summary>
	Source,

	/// <summary>The project of the documents.</summary>
	Project,

	/// <summary>The document.</summary>
	Document,
}
