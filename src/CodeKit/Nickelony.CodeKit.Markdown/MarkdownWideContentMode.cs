namespace Nickelony.CodeKit.Markdown;

/// <summary>What rendered Markdown does with a block that cannot fit the width limit of its theme.</summary>
/// <remarks>
/// A table is the block that needs more room than the limit: its cells wrap down to a narrow column, and a table with too many columns
/// for that has no narrower layout. The enum can grow, so a later strategy is a new member and not a second option, and a consumer that switches
/// over it keeps a default branch.
/// </remarks>
public enum MarkdownWideContentMode
{
	/// <summary>The content stays within the width limit and what does not fit is clipped.</summary>
	Clip = 0,

	/// <summary>
	/// The content grows to the room its widest table needs when that exceeds the width limit, and the viewer scrolls horizontally to the rest,
	/// as long as scrolling is allowed.
	/// </summary>
	ScrollHorizontally = 1,
}
