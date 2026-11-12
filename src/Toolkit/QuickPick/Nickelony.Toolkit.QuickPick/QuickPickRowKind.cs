namespace Nickelony.Toolkit.QuickPick;

/// <summary>Specifies what a <see cref="QuickPickRow"/> shows.</summary>
/// <remarks>
/// The enum can grow if a list shows another kind of row, so a host that switches over it keeps a default branch.
/// </remarks>
public enum QuickPickRowKind
{
	/// <summary>An item, which becomes active and is accepted unless it is disabled.</summary>
	Item = 0,

	/// <summary>The separator above a group of items, which never becomes active.</summary>
	Separator = 1,

	/// <summary>The message that stands in for an empty list, which never becomes active.</summary>
	Message = 2,
}
