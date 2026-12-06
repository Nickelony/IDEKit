namespace Nickelony.Toolkit.EditorConfig;

/// <summary>Identifies what a level of indentation is made of.</summary>
/// <remarks>
/// The set is closed because a level of indentation is made of spaces or of tabs, so a <see langword="switch"/> over it
/// needs no default branch.
/// </remarks>
public enum IndentStyle
{
	/// <summary>A level is a run of spaces.</summary>
	Spaces = 0,

	/// <summary>A level is a tab character.</summary>
	Tabs = 1,
}
