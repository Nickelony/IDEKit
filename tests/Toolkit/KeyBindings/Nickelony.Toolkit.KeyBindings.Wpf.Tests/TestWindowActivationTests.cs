using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

[STATestClass]
public sealed class TestWindowActivationTests
{
	private const int WindowProcedureIndex = -4;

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
}
