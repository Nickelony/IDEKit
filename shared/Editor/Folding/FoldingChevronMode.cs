#if AVALONIA

namespace Nickelony.CodeKit.Editor.Avalonia.Folding;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Folding;

#endif

/// <summary>
/// When a <see cref="FoldingChevronMargin"/> shows the chevron of an expanded fold; the chevron of a collapsed fold
/// always shows.
/// </summary>
/// <remarks>
/// The enum can grow as the margin learns another moment to show the chevron, and an existing value keeps its meaning.
/// </remarks>
public enum FoldingChevronMode
{
	/// <summary>
	/// The chevrons fade in while the pointer rests anywhere on the gutter and fade out when it leaves.
	/// </summary>
	OnGutterHover,

	/// <summary>The chevrons show at all times.</summary>
	Always,

	/// <summary>The chevrons of expanded folds never show.</summary>
	Never,
}
