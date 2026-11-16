using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>
/// Runs the sample application on the Avalonia headless platform, so a test drives the real main window
/// without a display.
/// </summary>
internal static partial class SampleTestHost
{
	private static readonly object s_gate = new();

	private static HeadlessUnitTestSession? s_session;

	/// <summary>The shared session, started on first use.</summary>
	internal static HeadlessUnitTestSession Instance
	{
		get
		{
			lock (s_gate)
				return s_session ??= HeadlessUnitTestSession.StartNew(typeof(HeadlessEntry));
		}
	}

	/// <summary>
	/// Runs an asynchronous test body on the UI thread while the session pumps its dispatcher, so continuations return
	/// to that thread.
	/// </summary>
	internal static Task RunAsync(Func<Task> body)
	{
		return Instance.Dispatch(
			async () =>
			{
				await body();
				return true;
			},

			CancellationToken.None
		);
	}

	/// <summary>
	/// Stops the dock of the window, disposes the workbench of the window and closes the window, so no watcher,
	/// timer or queued reconcile outlives the test.
	/// </summary>
	internal static async Task CloseWindowAsync(SampleWindow window)
	{
		window.StopDock();

		await window.Workbench.DisposeAsync();
		window.Close();
	}

	/// <summary>
	/// The entry point the headless session builds its application from: the sample application over Skia rendering.
	/// </summary>
	internal static class HeadlessEntry
	{
		public static AppBuilder BuildAvaloniaApp() =>
			AppBuilder.Configure<SampleApplication>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
	}

	// The dock realizes the controls of its documents and panels from jobs that it queues after the first layout, so one pass of the queue puts them in
	// the tree.
	static partial void Settle(SampleWindow window) => Dispatcher.UIThread.RunJobs();
}
