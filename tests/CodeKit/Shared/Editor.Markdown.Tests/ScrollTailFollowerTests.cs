#if AVALONIA
namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the rule that keeps the end of a growing list in view until the person scrolls away from it.
/// </summary>
[TestClass]
public sealed class ScrollTailFollowerTests
{
	[TestMethod]
	public void Update_AGrowingListThatIsFollowed_AsksForAScrollToTheEnd()
	{
		var follower = new ScrollTailFollower();

		Assert.IsTrue(follower.IsFollowing);
		Assert.IsTrue(follower.Update(offset: 100.0, viewport: 300.0, extent: 600.0, extentChange: 40.0));
		Assert.IsTrue(follower.IsFollowing);
	}

	[TestMethod]
	public void Update_AListThatFitsTheView_AsksForNothing()
	{
		var follower = new ScrollTailFollower();
		Assert.IsFalse(follower.Update(offset: 0.0, viewport: 300.0, extent: 200.0, extentChange: 20.0));
	}

	[TestMethod]
	public void Update_ThePersonScrollsUp_StopsFollowingAndGrowthAsksForNothing()
	{
		var follower = new ScrollTailFollower();

		Assert.IsFalse(follower.Update(offset: 100.0, viewport: 300.0, extent: 900.0, extentChange: 0.0));
		Assert.IsFalse(follower.IsFollowing);
		Assert.IsFalse(follower.Update(offset: 100.0, viewport: 300.0, extent: 940.0, extentChange: 40.0));
		Assert.IsFalse(follower.IsFollowing);
	}

	[TestMethod]
	public void Update_ThePersonScrollsBackToTheEnd_FollowsAgain()
	{
		var follower = new ScrollTailFollower();

		follower.Update(offset: 100.0, viewport: 300.0, extent: 900.0, extentChange: 0.0);

		Assert.IsFalse(follower.Update(offset: 599.0, viewport: 300.0, extent: 900.0, extentChange: 0.0));
		Assert.IsTrue(follower.IsFollowing);
	}

	[TestMethod]
	public void Follow_AfterTheLeftEnd_FollowsAgain()
	{
		var follower = new ScrollTailFollower();

		follower.Update(offset: 0.0, viewport: 300.0, extent: 900.0, extentChange: 0.0);
		follower.Follow();

		Assert.IsTrue(follower.IsFollowing);
	}
}
