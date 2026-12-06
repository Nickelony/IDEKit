namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>Where a find bar looks for matches; the values are in the order that the bar lists them.</summary>
/// <remarks>
/// The enum can grow as the find bar learns another place to look for matches, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum FindScopeKind
{
	/// <summary>The innermost block of the document around the caret, which the host of the bar names.</summary>
	CurrentBlock = 0,

	/// <summary>The lines that were selected when the scope was chosen.</summary>
	Selection = 1,

	/// <summary>The whole document of the editor.</summary>
	CurrentDocument = 2,

	/// <summary>Every document that the host has open.</summary>
	OpenDocuments = 3,

	/// <summary>The files of the project of the host.</summary>
	Project = 4,
}
