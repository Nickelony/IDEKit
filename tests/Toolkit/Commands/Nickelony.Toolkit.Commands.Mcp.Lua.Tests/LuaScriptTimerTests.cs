namespace Nickelony.Toolkit.Commands.Mcp.Lua.Tests;

/// <summary>
/// Pins the clock of a script: it cancels at the end of the time, and a pause leaves the time that was left.
/// </summary>
[TestClass]
public sealed class LuaScriptTimerTests
{
	private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10.0);

	[TestMethod]
	public async Task Timer_CancelsTheRunWhenTheTimeIsUsedUp()
	{
		using var run = new CancellationTokenSource();
		using var timer = new LuaScriptTimer(TimeSpan.FromMilliseconds(100.0), run);

		await TestPolling.UntilAsync(() => run.IsCancellationRequested, s_wait);
	}

	[TestMethod]
	public async Task Timer_APause_StopsTheCountAndTheResumeGivesBackTheTimeThatWasLeft()
	{
		using var run = new CancellationTokenSource();
		using var timer = new LuaScriptTimer(TimeSpan.FromMilliseconds(500.0), run);

		await Task.Delay(200);
		timer.Pause();
		await Task.Delay(800);

		Assert.IsFalse(run.IsCancellationRequested, "a paused timer counts no time");

		timer.Resume();
		await Task.Delay(100);

		Assert.IsFalse(run.IsCancellationRequested, "about 200 of the 300 milliseconds that were left have passed");

		await TestPolling.UntilAsync(() => run.IsCancellationRequested, s_wait);
	}

	[TestMethod]
	public async Task Timer_NestedPauses_ResumeOnlyWhenTheLastOneEnds()
	{
		using var run = new CancellationTokenSource();
		using var timer = new LuaScriptTimer(TimeSpan.FromMilliseconds(200.0), run);

		timer.Pause();
		timer.Pause();

		timer.Resume();

		await Task.Delay(500);

		Assert.IsFalse(run.IsCancellationRequested);

		timer.Resume();

		await TestPolling.UntilAsync(() => run.IsCancellationRequested, s_wait);
	}

	[TestMethod]
	public async Task Timer_DisposedBeforeTheTimeIsUp_CancelsNothing()
	{
		using var run = new CancellationTokenSource();

		var timer = new LuaScriptTimer(TimeSpan.FromMilliseconds(100.0), run);

		timer.Dispose();

		await Task.Delay(400);

		Assert.IsFalse(run.IsCancellationRequested);
	}
}
