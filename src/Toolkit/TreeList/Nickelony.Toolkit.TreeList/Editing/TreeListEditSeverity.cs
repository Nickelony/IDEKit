namespace Nickelony.Toolkit.TreeList;

/// <summary>How serious a problem with the typed name is.</summary>
public enum TreeListEditSeverity
{
	/// <summary>The name cannot be committed.</summary>
	Error = 0,

	/// <summary>The name can be committed, and the user sees the message.</summary>
	Warning = 1,
}
