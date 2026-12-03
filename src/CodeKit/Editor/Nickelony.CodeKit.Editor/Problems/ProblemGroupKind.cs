namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Names the property of a problem that a group of the tracker shares.</summary>
public enum ProblemGroupKind
{
	/// <summary>The tool that reported the problems.</summary>
	Source,

	/// <summary>The project of the documents.</summary>
	Project,

	/// <summary>The document.</summary>
	Document,
}
