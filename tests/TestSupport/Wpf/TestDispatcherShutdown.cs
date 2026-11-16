using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Nickelony.Testing;

/// <summary>
/// Finds the windows that a test left shown on its thread and shuts the dispatcher of the thread down.
/// </summary>
/// <remarks>
/// <para>
/// WPF keeps hidden windows for each thread that uses a dispatcher,
/// and they live until that dispatcher shuts down. A thread that ends while one of them is alive can receive
/// a message from another thread in the instant it exits, such as a system broadcast. Windows then runs the managed
/// window procedure of WPF on a thread that the runtime has already detached, and the runtime terminates the test host
/// with a <see cref="NullReferenceException"/> whose message lookup recurses.
/// </para>
/// <para>
/// Shutting the dispatcher down on the thread that owns it destroys
/// those windows first, so the thread ends with none. WPF stops its media system when the last dispatcher that uses
/// it shuts down, and starting it again costs about a tenth of a second, so a hidden window on a background thread
/// of the process keeps it running between tests.
/// </para>
/// </remarks>
internal static class TestDispatcherShutdown
{
	private static readonly Lazy<bool> s_mediaKeepAlive = new(StartMediaKeepAlive);

	/// <summary>Lists the windows that are shown on the thread of the dispatcher.</summary>
	/// <param name="dispatcher">The dispatcher whose windows to list.</param>
	/// <returns>One description per window, naming the content it hosts.</returns>
	/// <remarks>
	/// A window counts when its source is not disposed and the window is visible. A popup that closed
	/// (its <see cref="Popup.IsOpen"/> is <see langword="false"/>) keeps its source until the dispatcher
	/// runs the deferred disposal, and its window can stay visible until then, so it does not count. The hidden windows
	/// that WPF keeps for the thread have no source, so they do not count either.
	/// </remarks>
	internal static IReadOnlyList<string> FindShownWindows(Dispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);

		List<string> windows = [];

		foreach (HwndSource source in SourcesOf(dispatcher))
		{
			if (!source.IsDisposed && IsWindowVisible(source.Handle) && !IsClosedPopup(source))
				windows.Add(Describe(source));
		}

		return windows;
	}

	/// <summary>
	/// Shuts down the dispatcher of the current thread when it has one, which destroys every window the thread
	/// still owns.
	/// </summary>
	/// <returns>
	/// The windows that were shown on the thread before the shutdown, as <see cref="FindShownWindows"/> lists them.
	/// </returns>
	internal static IReadOnlyList<string> ShutDownCurrentThread()
	{
		_ = s_mediaKeepAlive.Value;

		var dispatcher = Dispatcher.FromThread(Thread.CurrentThread);

		if (dispatcher is null || dispatcher.HasShutdownFinished)
			return [];

		IReadOnlyList<string> windows = FindShownWindows(dispatcher);

		dispatcher.InvokeShutdown();

		return windows;
	}

	// The thread lives as long as the process. A session without a window station cannot create the window, and the tests that need one report
	// themselves inconclusive, so the thread ends and nothing is kept.
	private static bool StartMediaKeepAlive()
	{
		var ready = new ManualResetEventSlim();

		var thread = new Thread(() =>
		{
			try
			{
				using var window = new HwndSource(
					new HwndSourceParameters("test-media-keep-alive")
					{
						WindowStyle = 0,
						Width = 1,
						Height = 1,
					}
				);

				ready.Set();
				Dispatcher.Run();
			}
			catch (Win32Exception)
			{
				// No window station: there is nothing to keep running.
			}
			finally
			{
				ready.Set();
			}
		})
		{
			IsBackground = true,
			Name = "WPF media keep-alive",
		};

		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		ready.Wait();

		return true;
	}

	private static IEnumerable<HwndSource> SourcesOf(Dispatcher dispatcher)
	{
		foreach (PresentationSource source in PresentationSource.CurrentSources)
		{
			if (source is HwndSource hwndSource && hwndSource.Dispatcher == dispatcher)
				yield return hwndSource;
		}
	}

	private static bool IsClosedPopup(HwndSource source) => source.RootVisual is FrameworkElement { Parent: Popup { IsOpen: false } };

	private static string Describe(HwndSource source)
	{
		string content = source.RootVisual?.GetType().Name ?? "no content";

		return source.RootVisual switch
		{
			Window { Title.Length: > 0 } window => $"{content} '{window.Title}'",
			FrameworkElement { Parent: Popup popup } => $"{popup.GetType().Name} showing {popup.Child?.GetType().Name ?? "nothing"}",
			_ => content,
		};
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(IntPtr window);
}
