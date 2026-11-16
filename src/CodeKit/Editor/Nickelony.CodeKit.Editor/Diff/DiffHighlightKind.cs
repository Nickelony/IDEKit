namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>
/// Tells a diff view which color a changed line or word takes: the removed color of the original side or the added
/// color of the modified side.
/// </summary>
public enum DiffHighlightKind
{
	/// <summary>Text that the original side has and the modified side lacks.</summary>
	Removed = 0,

	/// <summary>Text that the modified side has and the original side lacks.</summary>
	Added = 1,
}
