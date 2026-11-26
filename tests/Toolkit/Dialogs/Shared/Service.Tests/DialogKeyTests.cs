#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Input;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the keys of a dialog from one source for both toolkits: Enter accepts and Escape cancels through the buttons of
/// the frame, in an overlay and in a window, and the keys honor the validation, the busy state and the veto of the view model.
/// </summary>
[STATestClass]
public sealed class DialogKeyTests
{
	private static readonly DialogOptions s_overlay = DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay };

	[TestMethod]
	public void Enter_InAnOverlay_TellsTheViewItIsAccepting_AndAcceptsWithTheAcceptedResult()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			var view = (TestDialogView)DialogTestHelpers.FramesIn(owner).Single().Content!;

			DialogTestHelpers.PressKey(view.Field, Key.Enter);

			Assert.AreEqual("accepted:Moat", DialogTestHelpers.Await(result));
			Assert.AreEqual(1, view.AcceptingCalls, "The frame tells the view before the accept button reads the state.");
			Assert.AreEqual(0, dialog.CanCloseCalls, "Accept is the decision of the user, so it asks no veto.");
			Assert.AreEqual(1, dialog.ClosedCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Escape_InAnOverlay_AsksTheVeto_AndDismisses_AndAVetoKeepsTheDialogOpen()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel { AllowsClose = false };

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			var view = (TestDialogView)DialogTestHelpers.FramesIn(owner).Single().Content!;

			DialogTestHelpers.PressKey(view.Field, Key.Escape);

			Assert.AreEqual(1, dialog.CanCloseCalls);
			Assert.IsFalse(result.IsCompleted, "The veto keeps the dialog open.");

			dialog.AllowsClose = true;

			DialogTestHelpers.PressKey(view.Field, Key.Escape);

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			Assert.AreEqual(2, dialog.CanCloseCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_InAnOverlay_AcceptsNothingWhileAnErrorStands_AndEscapeStopsTheWorkOfABusyViewModelFirst()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();
			var view = (TestDialogView)frame.Content!;

			dialog.Name = string.Empty;

			DialogTestHelpers.PressKey(view.Field, Key.Enter);

			Assert.IsFalse(result.IsCompleted, "The accept button is disabled while an error stands.");

			dialog.Name = "Moat";

			IDisposable busy = dialog.Work();

			CancellationToken token = dialog.CurrentToken;

			// The frame disables its content while the view model is busy, so the key goes through the cancel button.
			DialogTestHelpers.PressKey(DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Cancel), Key.Escape);

			Assert.IsTrue(token.IsCancellationRequested, "Escape stops the work first.");
			Assert.IsFalse(result.IsCompleted);

			busy.Dispose();

			DialogTestHelpers.PressKey(view.Field, Key.Escape);

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_InAWindow_TellsTheViewItIsAccepting_AndAccepts()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowAsync(new TestDialogViewModel(), dialog);

			DialogTestHelpers.Pump(DialogTestHelpers.WindowOfView(view!));
			DialogTestHelpers.PressKey(view!.Field, Key.Enter);

			Assert.AreEqual("accepted:Moat", DialogTestHelpers.Await(result));
			Assert.AreEqual(1, view.AcceptingCalls);
			Assert.AreEqual(0, dialog.CanCloseCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Escape_InAWindow_AsksTheVeto_AndDismisses()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowAsync(new TestDialogViewModel(), dialog);

			DialogTestHelpers.Pump(DialogTestHelpers.WindowOfView(view!));
			DialogTestHelpers.PressKey(view!.Field, Key.Escape);

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			Assert.AreEqual(1, dialog.CanCloseCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	private static DialogViewLocator Locator() => new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
}
