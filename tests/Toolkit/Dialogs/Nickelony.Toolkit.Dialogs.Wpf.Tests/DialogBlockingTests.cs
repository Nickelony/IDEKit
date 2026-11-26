using System.Windows;
using System.Windows.Threading;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

/// <summary>
/// Verifies the blocking <c>ShowDialog</c> of the WPF service: it shows a window, runs the loop of the caller until the
/// dialog ends, tells the view model that it closed before it returns, and refuses the overlay that cannot block.
/// </summary>
[STATestClass]
public sealed class DialogBlockingTests
{
	private static readonly DialogOptions s_window = DialogOptions.Default with { Presentation = ModalPresentationMode.Window };

	[TestMethod]
	public void ShowDialog_BlocksUntilTheDialogEnds_AndReturnsTheAcceptedResultAfterTheClosedHook()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();
			var opened = 0;
			var closedWhenAccepted = -1;
			var windowTitle = string.Empty;

			// The queued action runs inside the loop of the dialog, where it finds the window and presses accept.
			_ = Dispatcher.CurrentDispatcher.BeginInvoke(
				DispatcherPriority.Background,
				() =>
				{
					Window window = DialogTestHelpers.WindowOfView(view!);

					windowTitle = window.Title;
					opened = dialog.OpenedCalls;

					DialogFrame frame = DialogTestHelpers.FramesIn(window).Single();

					DialogTestHelpers.Click(DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Default));

					closedWhenAccepted = dialog.ClosedCalls;
				}
			);

			string result = service.ShowDialog(new TestDialogViewModel(), dialog, s_window);

			Assert.AreEqual("accepted:Moat", result);
			Assert.AreEqual("Rename", windowTitle);
			Assert.AreEqual(1, opened, "The dialog was on screen while the call blocked.");
			Assert.AreEqual(0, closedWhenAccepted, "The view model is told after the dialog ended, not while it ends.");
			Assert.AreEqual(1, dialog.ClosedCalls, "The hook ran before the call returned.");
			Assert.IsFalse(service.Close(dialog), "The service forgot the view model.");
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ShowDialog_ReturnsTheDismissedResult_WhenTheServiceClosesTheDialogFromTheLoop()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			_ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => Assert.IsTrue(service.Close(dialog)));

			Assert.AreEqual(TestDialogViewModel.DismissedText, service.ShowDialog(new TestDialogViewModel(), dialog, s_window));
			Assert.AreEqual(1, dialog.ClosedCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ShowDialog_RefusesTheOverlay_AndLeavesTheViewModelFree()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
			var overlay = DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay };
			var dialog = new TestDialogViewModel();

			DialogService service = DialogTestHelpers.CreateService(locator, owner);

			Assert.ThrowsExactly<InvalidOperationException>(() => service.ShowDialog(new TestDialogViewModel(), dialog, overlay));

			DialogService overlayByDefault = DialogTestHelpers.CreateService(locator, owner, DialogServiceOptions.Default with { Dialog = overlay });

			Assert.ThrowsExactly<InvalidOperationException>(() => overlayByDefault.ShowDialog(new TestDialogViewModel(), dialog));

			Assert.IsEmpty(DialogTestHelpers.FramesIn(owner));
			Assert.AreEqual(0, dialog.ClosedCalls, "A dialog that never showed is never told that it closed.");
			Assert.IsFalse(service.Close(dialog));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ShowDialog_RefusesASecondDialogForTheViewModelAndANullViewModel()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			Task<string> shown = service.ShowDialogAsync(new TestDialogViewModel(), dialog, DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay });

			Assert.ThrowsExactly<InvalidOperationException>(() => service.ShowDialog(new TestDialogViewModel(), dialog, s_window));
			Assert.ThrowsExactly<ArgumentNullException>(() => service.ShowDialog<string>(owner: null, dialog: null!));

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(shown));
		}
		finally
		{
			owner.Close();
		}
	}
}
