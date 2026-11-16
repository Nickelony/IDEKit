using Avalonia.Headless;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia.Tests;

/// <summary>
/// Runs a test body on the UI thread of one shared headless session, so a test builds the dock and its windows
/// without a display.
/// </summary>
internal static class HeadlessTestHelpers
{
	private static readonly object s_gate = new();

	private static HeadlessUnitTestSession? s_session;

	private static HeadlessUnitTestSession Session
	{
		get
		{
			lock (s_gate)
				return s_session ??= HeadlessUnitTestSession.StartNew(typeof(TestDockApplication));
		}
	}

	/// <summary>
	/// Runs the body while the session pumps its dispatcher, so continuations return to the UI thread.
	/// </summary>
	internal static Task RunAsync(Func<Task> body)
	{
		return Session.Dispatch(
			async () =>
			{
				await body();
				return true;
			},

			CancellationToken.None
		);
	}

	/// <summary>
	/// Waits until the condition holds, letting the UI thread run in between, or fails after the timeout.
	/// </summary>
	internal static async Task WaitUntilAsync(Func<bool> condition, string because, int timeoutMilliseconds = 10_000)
	{
		DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);

		while (!condition())
		{
			Assert.IsLessThan(deadline, DateTime.UtcNow, because);
			await Task.Delay(25);
		}
	}
}
