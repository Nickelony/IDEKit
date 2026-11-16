#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the fade of a drawn surface: it follows the elapsed time on a smoothstep curve and turns
/// back from where it got.
/// </summary>
[STATestClass]
public sealed class FadeTransitionTests
{
	private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1.0);

	[TestMethod]
	public void Value_WhileAFadeInRuns_FollowsTheSmoothstepOfTheElapsedTime()
	{
		int changes = 0;
		var fade = new FadeTransition(() => changes++);

		fade.FadeTo(visible: true, s_second);

		Assert.IsTrue(fade.IsRunning);
		Assert.AreEqual(0.0, fade.Value);

		fade.Advance(TimeSpan.FromSeconds(0.25));

		Assert.AreEqual(
			expected: 0.15625,
			actual: fade.Value,
			delta: 1e-9,
			message: "A quarter of the time is 0.25 of the progress, which the smoothstep maps to 0.15625."
		);

		fade.Advance(TimeSpan.FromSeconds(0.25));

		Assert.AreEqual(0.5, fade.Value, delta: 1e-9);

		fade.Advance(s_second);

		Assert.AreEqual(1.0, fade.Value);
		Assert.IsFalse(fade.IsRunning, "A fade that reached its end stops its clock.");
		Assert.AreEqual(3, changes);
	}

	[TestMethod]
	public void FadeTo_WhileAFadeRuns_TurnsBackFromTheValueItReached()
	{
		var fade = new FadeTransition(() => { });

		fade.FadeTo(visible: true, s_second);
		fade.Advance(TimeSpan.FromSeconds(0.5));
		fade.FadeTo(visible: false, s_second);
		fade.Advance(TimeSpan.FromSeconds(0.25));

		Assert.AreEqual(
			expected: 0.15625,
			actual: fade.Value,
			delta: 1e-9,
			message: "The fade out started at half and ran a quarter of the duration."
		);

		fade.Advance(s_second);

		Assert.AreEqual(0.0, fade.Value);
		Assert.IsFalse(fade.IsRunning);
	}

	[TestMethod]
	public void FadeTo_WithAZeroDuration_JumpsToTheEnd()
	{
		int changes = 0;
		var fade = new FadeTransition(() => changes++);

		fade.FadeTo(visible: true, TimeSpan.Zero);

		Assert.AreEqual(1.0, fade.Value);
		Assert.IsFalse(fade.IsRunning);

		fade.FadeTo(visible: false, TimeSpan.Zero);

		Assert.AreEqual(0.0, fade.Value);
		Assert.AreEqual(2, changes);
	}

	[TestMethod]
	public void FadeTo_TowardTheEndThatItIsAtAlready_ChangesNothing()
	{
		int changes = 0;
		var fade = new FadeTransition(() => changes++);

		fade.FadeTo(visible: false, s_second);

		Assert.IsFalse(fade.IsRunning);
		Assert.AreEqual(0, changes);
	}

	[TestMethod]
	public void Jump_WhileAFadeRuns_EndsItAtTheGivenProgress()
	{
		var fade = new FadeTransition(() => { });

		fade.FadeTo(visible: true, s_second);
		fade.Jump(progress: 0.0);

		Assert.IsFalse(fade.IsRunning);
		Assert.AreEqual(0.0, fade.Value);
	}
}
