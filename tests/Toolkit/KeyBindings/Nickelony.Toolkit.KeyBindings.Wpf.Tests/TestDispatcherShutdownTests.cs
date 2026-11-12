using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Pins what ends the thread of an STA test safely: a window that a test left shown is found, and the shutdown of the dispatcher leaves the
/// thread with no window of WPF, so a message sent from another thread as the thread exits finds none.
/// </summary>
[STATestClass]
public sealed class TestDispatcherShutdownTests
{
	private const string WpfWindowClassPrefix = "HwndWrapper";

	private delegate bool EnumThreadWindowsProc(IntPtr hWnd, IntPtr lParam);

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void FindShownWindows_AShownWindow_IsListedUntilItIsClosed()
	{
		HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border());
		IReadOnlyList<string> whileShown;

		try
		{
			whileShown = TestDispatcherShutdown.FindShownWindows(window.Dispatcher);
		}
		finally
		{
			window.Dispose();
		}

		Assert.HasCount(1, whileShown);
		StringAssert.Contains(whileShown[0], nameof(HostWindow));
		Assert.IsEmpty(TestDispatcherShutdown.FindShownWindows(window.Dispatcher));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void FindShownWindows_AnOpenPopup_IsListedAndAClosedPopupIsNot()
	{
		using HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border { Width = 100, Height = 100 });

		var popup = new Popup
		{
			PlacementTarget = (Border)window.Content,
			Child = new Border { Width = 50, Height = 50 },
			StaysOpen = true,
			AllowsTransparency = true,
			IsOpen = true,
		};

		IReadOnlyList<string> whileOpen = TestDispatcherShutdown.FindShownWindows(window.Dispatcher);

		popup.IsOpen = false;

		IReadOnlyList<string> afterClose = TestDispatcherShutdown.FindShownWindows(window.Dispatcher);

		Assert.HasCount(2, whileOpen);
		CollectionAssert.Contains(whileOpen.ToList(), "Popup showing Border");
		Assert.HasCount(1, afterClose);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void ShutDownCurrentThread_AShownWindow_ReportsItAndLeavesNoWindowOfWpfOnTheThread()
	{
		HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border());
		Dispatcher dispatcher = window.Dispatcher;
		IntPtr handle = new WindowInteropHelper(window).Handle;

		Assert.IsNotEmpty(WindowClassesOfWpfOnThisThread(), "The shown window leaves WPF windows on the thread, so the shutdown has something to destroy.");

		IReadOnlyList<string> leftShown = TestDispatcherShutdown.ShutDownCurrentThread();

		Assert.HasCount(1, leftShown);
		Assert.IsTrue(dispatcher.HasShutdownFinished);
		Assert.IsFalse(IsWindow(handle));
		Assert.IsEmpty(WindowClassesOfWpfOnThisThread());
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void ShutDownCurrentThread_AfterTheTestShutTheDispatcherDown_ReportsNothing()
	{
		HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border());

		window.Dispatcher.InvokeShutdown();

		Assert.IsEmpty(TestDispatcherShutdown.ShutDownCurrentThread());
	}

	[TestMethod]
	public void ShutDownCurrentThread_OnAThreadWithoutADispatcher_ReportsNothingAndCreatesNone()
	{
		Assert.IsNull(Dispatcher.FromThread(Thread.CurrentThread), "The test thread starts without a dispatcher.");

		Assert.IsEmpty(TestDispatcherShutdown.ShutDownCurrentThread());
		Assert.IsNull(Dispatcher.FromThread(Thread.CurrentThread));
	}

	[TestMethod]
	public void FailLeftShownWindows_WithWindowsShown_FailsEachPassedResultAndNamesTheWindows()
	{
		TestResult[] results = [new() { Outcome = UnitTestOutcome.Passed }, new() { Outcome = UnitTestOutcome.Failed }];
		Exception own = new InvalidOperationException("The test's own failure.");

		results[1].TestFailureException = own;

		WpfTestMethodAttribute.FailLeftShownWindows(["HostWindow 'first'", "Popup showing Border"], results);

		Assert.AreEqual(UnitTestOutcome.Failed, results[0].Outcome);

		StringAssert.Contains(results[0].TestFailureException?.Message, "2 window(s) shown");
		StringAssert.Contains(results[0].TestFailureException?.Message, "HostWindow 'first', Popup showing Border");

		Assert.AreSame(own, results[1].TestFailureException);
	}

	[TestMethod]
	public void FailLeftShownWindows_WithNoWindowShown_KeepsTheResults()
	{
		TestResult[] results = [new() { Outcome = UnitTestOutcome.Passed }];

		WpfTestMethodAttribute.FailLeftShownWindows([], results);

		Assert.AreEqual(UnitTestOutcome.Passed, results[0].Outcome);
		Assert.IsNull(results[0].TestFailureException);
	}

	// The windows that WPF keeps for a thread, which the runtime wraps in HwndWrapper classes: the top-level hidden ones and the message-only
	// one of the dispatcher.
	private static List<string> WindowClassesOfWpfOnThisThread()
	{
		List<string> classes = [];
		uint thread = GetCurrentThreadId();

		EnumThreadWindowsProc collect = (window, _) =>
		{
			classes.Add(ClassOf(window));
			return true;
		};

		EnumThreadWindows(thread, collect, IntPtr.Zero);

		IntPtr messageOnly = IntPtr.Zero;

		while ((messageOnly = FindWindowEx(parent: new IntPtr(-3), childAfter: messageOnly, className: null, title: null)) != IntPtr.Zero)
		{
			if (GetWindowThreadProcessId(messageOnly, out _) == thread)
				classes.Add(ClassOf(messageOnly));
		}

		return [.. classes.Where(name => name.StartsWith(WpfWindowClassPrefix, StringComparison.Ordinal))];
	}

	private static string ClassOf(IntPtr window)
	{
		var name = new StringBuilder(256);
		int length = GetClassName(window, name, name.Capacity);

		return name.ToString(0, length);
	}

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumThreadWindows(uint threadId, EnumThreadWindowsProc callback, IntPtr lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(IntPtr window, StringBuilder name, int maxCount);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? title);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindow(IntPtr window);
}
