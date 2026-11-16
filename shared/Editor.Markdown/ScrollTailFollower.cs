#if AVALONIA

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif

/// <summary>
/// Decides whether a scrolled list keeps its end in view while its content grows, until the person scrolls away
/// from the end.
/// </summary>
/// <remarks>
/// The list follows its end at the start. A change of the scroll position without a change of the content height
/// comes from the person or from the follower's own scroll, and it sets the follow state to whether the end is in view.
/// A growth of the content while following asks for a scroll to the end, and a growth while the person has scrolled
/// up asks for nothing.
/// </remarks>
internal sealed class ScrollTailFollower
{
	private const double EndTolerance = 2.0;

	/// <summary>Whether the list keeps its end in view.</summary>
	internal bool IsFollowing { get; private set; } = true;

	/// <summary>Takes the new scroll state of the list and says whether to scroll to the end now.</summary>
	/// <param name="offset">The distance from the start of the content to the top of the view.</param>
	/// <param name="viewport">The height of the view.</param>
	/// <param name="extent">The height of the content.</param>
	/// <param name="extentChange">
	/// How much the content height changed since the last state; <c>0</c> when only the position changed.
	/// </param>
	/// <returns><see langword="true"/> when the list is following its end and the content grew past the view.</returns>
	internal bool Update(double offset, double viewport, double extent, double extentChange)
	{
		if (extentChange == 0.0)
		{
			IsFollowing = offset + viewport >= extent - EndTolerance;
			return false;
		}

		return IsFollowing && offset + viewport < extent - EndTolerance;
	}

	/// <summary>Follows the end again, as after the person sent a message.</summary>
	internal void Follow() => IsFollowing = true;
}
