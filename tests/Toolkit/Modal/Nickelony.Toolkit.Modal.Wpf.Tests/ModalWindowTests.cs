using System.Windows;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

/// <summary>Verifies the WPF window of a modal: where it opens and what it takes from the options of the call.</summary>
[STATestClass]
public sealed class ModalWindowTests
{
	[TestMethod]
	public void TheWindow_OpensInsideTheScreens()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Window, out TestModalPanel panel, out ModalSession<string> session);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			Assert.IsGreaterThanOrEqualTo(SystemParameters.VirtualScreenLeft - 1.0, window.Left);
			Assert.IsGreaterThanOrEqualTo(SystemParameters.VirtualScreenTop - 1.0, window.Top);
			Assert.IsLessThanOrEqualTo(SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + 1.0, window.Left + window.ActualWidth);
			Assert.IsLessThanOrEqualTo(SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight + 1.0, window.Top + window.ActualHeight);

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheWindow_IsOwnedByTheOwner_AndSizesItselfToItsContent()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Window, out TestModalPanel panel, out ModalSession<string> session);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			Assert.AreSame(owner, window.Owner);
			Assert.AreEqual(SizeToContent.WidthAndHeight, window.SizeToContent);
			Assert.AreEqual(ResizeMode.NoResize, window.ResizeMode);

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOptions_SetTheTaskbarButtonAndTheTopmostStateOfTheWindow()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(
				owner,
				ModalPresentationMode.Window,
				out TestModalPanel panel,
				out ModalSession<string> session,
				options: ModalTestHelpers.Options(ModalPresentationMode.Window) with
				{
					ShowInTaskbar = true,
					Topmost = true,
				}
			);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			Assert.IsTrue(window.ShowInTaskbar);
			Assert.IsTrue(window.Topmost);

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}
}
