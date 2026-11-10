using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

[STATestClass]
public sealed class TestWindowActivationTests
{
	private const int WindowProcedureIndex = -4;
	private const int WindowMessageProbe = 0x8001;

	private delegate IntPtr WindowProcedure(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void Activate_ThenTheWindowSourceIsDisposed_RestoresTheWindowProcedureBeforeWpfTakesItsOwnOff()
	{
		HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border());

		IntPtr handle = new WindowInteropHelper(window).Handle;
		IntPtr original = GetWindowLongPtr(handle, WindowProcedureIndex);
		IntPtr duringDisposal = IntPtr.Zero;

		try
		{
			TestWindowActivation.Activate(window);

			Assert.AreNotEqual(original, GetWindowLongPtr(handle, WindowProcedureIndex));

			HwndSource source = HwndSource.FromHwnd(handle);

			source.Disposed += (_, _) => duringDisposal = GetWindowLongPtr(handle, WindowProcedureIndex);
		}
		finally
		{
			window.Dispose();
		}

		Assert.AreEqual(original, duringDisposal);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void Activate_ThenAnotherProcedureSitsOnTopWhenTheWindowSourceIsDisposed_KeepsPassingMessagesToThePreviousProcedure()
	{
		HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border());

		IntPtr handle = new WindowInteropHelper(window).Handle;
		IntPtr wpfProcedure = GetWindowLongPtr(handle, WindowProcedureIndex);

		bool belowSawProbe = false;
		bool probeSent = false;

		WindowProcedure? above = null;

		// The first procedure is below the helper's and swallows the probe, so the probe shows whether the helper still passes messages down.
		var below = new WindowProcedure(
			(hWnd, msg, wParam, lParam) =>
			{
				if (msg != WindowMessageProbe)
					return CallWindowProc(wpfProcedure, hWnd, msg, wParam, lParam);

				belowSawProbe = true;

				return IntPtr.Zero;
			}
		);

		SetWindowLongPtr(handle, WindowProcedureIndex, Marshal.GetFunctionPointerForDelegate(below));

		try
		{
			TestWindowActivation.Activate(window);

			IntPtr helperProcedure = GetWindowLongPtr(handle, WindowProcedureIndex);

			above = new WindowProcedure((hWnd, msg, wParam, lParam) => CallWindowProc(helperProcedure, hWnd, msg, wParam, lParam));

			SetWindowLongPtr(handle, WindowProcedureIndex, Marshal.GetFunctionPointerForDelegate(above));

			HwndSource.FromHwnd(handle).Disposed += (_, _) =>
			{
				probeSent = true;
				SendMessage(hWnd: handle, msg: WindowMessageProbe, wParam: IntPtr.Zero, lParam: IntPtr.Zero);
			};
		}
		finally
		{
			window.Dispose();

			GC.KeepAlive(above);
			GC.KeepAlive(below);
		}

		Assert.IsTrue(probeSent, "The window source was not disposed.");
		Assert.IsTrue(belowSawProbe);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void Activate_AfterAnEarlierHeldWindowClosed_HoldsTheNextWindow()
	{
		for (int round = 0; round < 3; round++)
		{
			using HostWindow window = WpfToolkitTestHost.ShowInHostWindow(new Border());

			TestWindowActivation.Deactivate(window);
			TestWindowActivation.Activate(window);

			Assert.IsTrue(window.IsActive);
		}
	}

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
	private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr newLong);

	[DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
	private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll")]
	private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
