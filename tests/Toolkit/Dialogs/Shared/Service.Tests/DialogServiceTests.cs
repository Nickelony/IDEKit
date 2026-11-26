#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the service from one source for both toolkits: it shows the view of a view model in a frame, over the window of
/// its owner, and the dialog ends with the result that the view model gives.
/// </summary>
[STATestClass]
public sealed class DialogServiceTests
{
	private static readonly DialogOptions s_overlay = DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay };

	[TestMethod]
	public void TheDialog_ShowsTheViewInAFrameOverTheOwner_AndAcceptEndsItWithTheAcceptedResult()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();
			var view = (TestDialogView)frame.Content!;

			Assert.AreSame(dialog, DialogTestHelpers.DataContextOf(view));
			Assert.AreSame(dialog, DialogTestHelpers.DataContextOf(frame));
			Assert.AreEqual(1, dialog.OpenedCalls);
			Assert.AreEqual(0, dialog.ClosedCalls);
			Assert.IsFalse(result.IsCompleted);

			DialogTestHelpers.Click(DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Default));

			Assert.AreEqual("accepted:Moat", DialogTestHelpers.Await(result));
			Assert.AreEqual(1, dialog.ClosedCalls);
			Assert.IsEmpty(DialogTestHelpers.FramesIn(owner));
			Assert.AreEqual(0, dialog.CanCloseCalls, "Accept is the decision of the user, so it asks no veto.");
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheCancelButton_AsksTheVeto_AndEndsTheDialogWithTheDismissedResult()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogTestHelpers.Click(DialogTestHelpers.ButtonOf(DialogTestHelpers.FramesIn(owner).Single(), ModalButtonRoles.Cancel));

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			Assert.AreEqual(1, dialog.CanCloseCalls);
			Assert.AreEqual(1, dialog.ClosedCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AVetoedCancel_KeepsTheDialogOpen()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel { AllowsClose = false };

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogTestHelpers.Click(DialogTestHelpers.ButtonOf(DialogTestHelpers.FramesIn(owner).Single(), ModalButtonRoles.Cancel));

			Assert.IsFalse(result.IsCompleted);
			Assert.HasCount(1, DialogTestHelpers.FramesIn(owner));

			Assert.IsTrue(service.Close(dialog), "A close of the service does not ask the veto.");
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AValidationError_DisablesTheAcceptButtonOfTheFrame_AndFixingItEnablesTheButton()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			_ = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			Button accept = DialogTestHelpers.ButtonOf(DialogTestHelpers.FramesIn(owner).Single(), ModalButtonRoles.Default);

			Assert.IsTrue(DialogTestHelpers.IsLive(accept));

			dialog.Name = string.Empty;

			Assert.IsFalse(DialogTestHelpers.IsLive(accept));

			dialog.Name = "Moat";

			Assert.IsTrue(DialogTestHelpers.IsLive(accept));

			Assert.IsTrue(service.Close(dialog));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ABusyViewModel_DisablesAcceptAndKeepsCancelLive_AndCancelStopsTheWorkFirst()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();
			Button accept = DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Default);
			Button cancel = DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Cancel);
			var view = (TestDialogView)frame.Content!;

			IDisposable busy = dialog.Work();

			CancellationToken token = dialog.CurrentToken;

			Assert.IsTrue(frame.IsBusy);
			Assert.IsFalse(DialogTestHelpers.IsLive(accept));
			Assert.IsTrue(DialogTestHelpers.IsLive(cancel));
			Assert.IsFalse(DialogTestHelpers.IsLive(view), "Only cancel is live, so the content of the frame is disabled.");

			DialogTestHelpers.Click(cancel);

			Assert.IsTrue(token.IsCancellationRequested);
			Assert.IsFalse(result.IsCompleted, "The first cancel stops the work and keeps the dialog open.");

			busy.Dispose();

			Assert.IsFalse(frame.IsBusy);
			Assert.IsTrue(DialogTestHelpers.IsLive(view));

			DialogTestHelpers.Click(cancel);

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheLabelsOfTheService_TextTheButtons_AndAViewModelOverridesThemForItsOwnDialog()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogServiceOptions options = DialogServiceOptions.Default with
			{
				Labels = DialogLabels.Default with { Accept = "Save", Cancel = "Keep" },
			};

			DialogService service = DialogTestHelpers.CreateService(Locator(), owner, options);
			var dialog = new TestDialogViewModel();

			_ = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();

			Assert.AreEqual("Save", frame.AcceptText);
			Assert.AreEqual("Keep", frame.CancelText);

			dialog.AcceptText = "Rename now";

			Assert.AreEqual("Rename now", frame.AcceptText);
			Assert.AreEqual("Keep", frame.CancelText);

			Assert.IsTrue(service.Close(dialog));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AViewThatIsNotFramed_ShowsAsItIs_WithTheViewModelAsItsDataContext()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView(), framed: false);
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			Assert.IsEmpty(DialogTestHelpers.FramesIn(owner));
			Assert.AreSame(dialog, DialogTestHelpers.DataContextOf(DialogTestHelpers.ViewsIn(owner).Single()));

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AViewModelThatImplementsOnlyTheResultContract_EndsItsDialogThroughItsRequest_AndTheFrameShowsNoButton()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<StubDialogViewModel>(() => new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new StubDialogViewModel();

			Task<int> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();

			Assert.IsFalse(frame.HasAcceptButton);
			Assert.IsFalse(frame.HasCancelButton);
			Assert.IsFalse(DialogTestHelpers.IsShown(DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Default)));
			Assert.IsFalse(DialogTestHelpers.IsShown(DialogTestHelpers.ButtonOf(frame, ModalButtonRoles.Cancel)));

			dialog.Finish(7);

			Assert.AreEqual(7, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ADialogWhoseViewModelHasNoView_FailsWhenItIsShown_AndLeavesTheViewModelFree()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(new DialogViewLocator(), owner);
			var dialog = new TestDialogViewModel();

			Assert.ThrowsExactly<InvalidOperationException>(() => service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay));
			Assert.IsFalse(service.Close(dialog));
			Assert.AreEqual(0, dialog.ClosedCalls, "A dialog that never opened is never told that it closed.");
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AViewModelShowsOneDialogAtATime()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> first = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			Assert.ThrowsExactly<InvalidOperationException>(() => service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay));

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(first));

			Task<string> again = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(again));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheServiceKnowsTheViewModelsItShows_ForActivateAndClose()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Assert.IsFalse(service.Activate(dialog));
			Assert.IsFalse(service.Close(dialog));

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			Assert.IsTrue(service.Activate(dialog));
			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));

			Assert.IsFalse(service.Activate(dialog));
			Assert.IsFalse(service.Close(dialog));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AToolWindow_ShowsBesideItsOwner_WithTheTitleOfTheViewModel_AndLeavesTheOwnerUsable()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			// A tool window is a window of its own, whatever presentation the options ask for.
			Task<string> result = service.ShowAsync(new TestDialogViewModel(), dialog, s_overlay);

			Assert.IsEmpty(DialogTestHelpers.FramesIn(owner), "The tool window is no overlay of its owner.");

			Window window = DialogTestHelpers.WindowOfView(view!);

			Assert.AreNotSame(owner, window);

			Assert.AreEqual("Rename", window.Title);
			Assert.IsTrue(DialogTestHelpers.IsLive(owner));

			Assert.IsTrue(service.Activate(dialog));
			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			Assert.AreEqual(1, dialog.ClosedCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AWindowThatTheUserCloses_AsksTheVeto_AndKeepsTheDialogOpenWhileItRefuses()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel { AllowsClose = false };

			Task<string> result = service.ShowAsync(new TestDialogViewModel(), dialog);

			Window window = DialogTestHelpers.WindowOfView(view!);

			window.Close();

			Assert.AreEqual(1, dialog.CanCloseCalls);
			Assert.IsFalse(result.IsCompleted);
			Assert.IsTrue(DialogTestHelpers.IsOpen(window));

			dialog.AllowsClose = true;

			window.Close();

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			Assert.AreEqual(1, dialog.ClosedCalls);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheFrame_StartsTheFocusInTheView_AndPassesTheAcceptingHookOn()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			TestDialogView? created = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => created = new TestDialogView { FocusesField = true });
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			_ = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			DialogTestHelpers.Pump(owner);

			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();

			Assert.AreEqual(1, created!.FocusRequests, "The frame asks its view where the focus starts.");

			((IModalContent)frame).OnAccepting();

			Assert.AreEqual(1, created.AcceptingCalls);

			Assert.IsTrue(service.Close(dialog));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AChangeFromAnotherThread_ReachesTheFrameThroughTheUiThread_WithoutAnException()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			TestDialogViewModel dialog = DialogTestHelpers.CreateOnUiContext(() => new TestDialogViewModel());

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			Button accept = DialogTestHelpers.ButtonOf(DialogTestHelpers.FramesIn(owner).Single(), ModalButtonRoles.Default);
			DialogFrame frame = DialogTestHelpers.FramesIn(owner).Single();
			var commandThreads = new List<int>();

			dialog.AcceptCommand.CanExecuteChanged += (_, _) => commandThreads.Add(Environment.CurrentManagedThreadId);

			DialogTestHelpers.RunOnOtherThread(() =>
			{
				dialog.Name = string.Empty;
				dialog.AcceptText = "Rename now";
			});

			DialogTestHelpers.Pump(owner);

			Assert.IsFalse(DialogTestHelpers.IsLive(accept), "The error that the worker set disables accept.");
			Assert.AreEqual("Rename now", frame.AcceptText);
			Assert.IsNotEmpty(commandThreads);
			Assert.IsTrue(commandThreads.All(threadId => threadId == Environment.CurrentManagedThreadId), "The command changes on the UI thread.");

			DialogTestHelpers.RunOnOtherThread(() => dialog.Name = "Moat");

			DialogTestHelpers.Pump(owner);

			Assert.IsTrue(DialogTestHelpers.IsLive(accept));

			IDisposable busy = dialog.Work();

			DialogTestHelpers.RunOnOtherThread(busy.Dispose);
			DialogTestHelpers.Pump(owner);

			Assert.IsFalse(frame.IsBusy, "A worker that ends the busy scope refreshes the frame on the UI thread.");
			Assert.IsTrue(DialogTestHelpers.IsLive(accept));

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ACloseOfTheService_CancelsTheBusyWork_BeforeTheViewModelIsToldThatTheDialogClosed()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

			using IDisposable busy = dialog.Work();

			CancellationToken token = dialog.CurrentToken;

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));

			Assert.IsTrue(token.IsCancellationRequested, "The work that the dialog started stops when the dialog is closed from outside.");
			Assert.IsTrue(dialog.TokenWasCanceledWhenClosed);
			Assert.AreEqual(1, dialog.ClosedCalls);
			Assert.AreEqual(0, dialog.CanCloseCalls, "A close of the service asks no veto.");
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AnOwnerThatCloses_CancelsTheBusyWorkOfTheDialogUnderItsOverlay()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
		var dialog = new TestDialogViewModel();

		Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

		using IDisposable busy = dialog.Work();

		CancellationToken token = dialog.CurrentToken;

		owner.Close();

		Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		Assert.IsTrue(token.IsCancellationRequested);
		Assert.AreEqual(1, dialog.ClosedCalls);
	}

	[TestMethod]
	public void ADialogWhoseViewModelFailsInItsOpenedHook_ReachesTheCaller_NeverGetsTheClosedHook_AndCanShowAgain()
	{
		foreach (DialogOptions options in new[] { s_overlay, DialogOptions.Default with { Presentation = ModalPresentationMode.Window } })
		{
			Window owner = DialogTestHelpers.ShowOwner();

			try
			{
				DialogService service = DialogTestHelpers.CreateService(Locator(), owner);
				var dialog = new TestDialogViewModel { ThrowsOnOpened = true };

				Exception failure = ShowThatFails(service, dialog, options, owner);

				Assert.AreEqual(TestDialogViewModel.OpenedFailure, failure.Message);
				Assert.AreEqual(1, dialog.OpenedCalls);
				Assert.AreEqual(0, dialog.ClosedCalls, "A dialog that failed to show is never told that it closed.");
				Assert.IsFalse(service.Close(dialog), "The service forgot the view model.");
				Assert.IsEmpty(DialogTestHelpers.FramesIn(owner));

				dialog.ThrowsOnOpened = false;

				Task<string> again = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

				Assert.IsTrue(service.Close(dialog), "The view model can show a dialog after a failure.");
				Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(again));
			}
			finally
			{
				owner.Close();
			}
		}
	}

	[TestMethod]
	public void AViewThatCannotShow_ReachesTheCaller_NeverGetsTheClosedHook_AndLeavesTheViewModelFree()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => null!, framed: false);
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var dialog = new TestDialogViewModel();

			Exception failure = ShowThatFails(service, dialog, s_overlay, owner);

			Assert.IsInstanceOfType<InvalidOperationException>(failure);
			Assert.AreEqual(0, dialog.OpenedCalls);
			Assert.AreEqual(0, dialog.ClosedCalls);
			Assert.IsFalse(service.Close(dialog));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheCaptionOfAnOverlay_FollowsTheTitleOfTheViewModel_ForAFramedAndAnUnframedView()
	{
		foreach (bool framed in new[] { true, false })
		{
			Window owner = DialogTestHelpers.ShowOwner();

			try
			{
				var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView(), framed);
				DialogService service = DialogTestHelpers.CreateService(locator, owner);
				var dialog = new TestDialogViewModel();

				Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog, s_overlay);

				ModalOverlay overlay = DialogTestHelpers.OverlaysIn(owner).Single();
				string ownerTitle = owner.Title;

				Assert.AreEqual("Rename", overlay.Caption);

				dialog.Title = "Rename the moat";

				Assert.AreEqual("Rename the moat", overlay.Caption);

				dialog.Title = null;

				Assert.IsNull(overlay.Caption);
				Assert.AreEqual(ownerTitle, owner.Title, "The title of the owner window is not the title of its overlay.");

				Assert.IsTrue(service.Close(dialog));
				Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			}
			finally
			{
				owner.Close();
			}
		}
	}

	[TestMethod]
	public void TheTitleOfAWindow_FollowsTheTitleOfTheViewModel_ForAFramedAndAnUnframedView()
	{
		foreach (bool framed in new[] { true, false })
		{
			Window owner = DialogTestHelpers.ShowOwner();

			try
			{
				TestDialogView? view = null;

				var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView(), framed);
				DialogService service = DialogTestHelpers.CreateService(locator, owner);
				var dialog = new TestDialogViewModel();
				string ownerTitle = owner.Title;

				Task<string> result = service.ShowAsync(new TestDialogViewModel(), dialog);

				Window window = DialogTestHelpers.WindowOfView(view!);

				Assert.AreEqual("Rename", window.Title);

				dialog.Title = "Rename the moat";

				Assert.AreEqual("Rename the moat", window.Title);

				dialog.Title = null;

				Assert.AreEqual(string.Empty, window.Title);
				Assert.AreEqual(ownerTitle, owner.Title);

				Assert.IsTrue(service.Close(dialog));
				Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
			}
			finally
			{
				owner.Close();
			}
		}
	}

	[TestMethod]
	public void ACallThatPassesNoOptions_ShowsTheDialogWithTheDefaultOptionsOfTheService()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogServiceOptions options = DialogServiceOptions.Default with { Dialog = s_overlay };
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner, options);
			var dialog = new TestDialogViewModel();

			Task<string> result = service.ShowDialogAsync(new TestDialogViewModel(), dialog);

			Assert.HasCount(1, DialogTestHelpers.FramesIn(owner), "The overlay is the default presentation of this service.");

			Assert.IsTrue(service.Close(dialog));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOptionsOfACall_ReplaceTheDefaultOptionsOfTheServiceWhole()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogServiceOptions options = DialogServiceOptions.Default with
			{
				Dialog = DialogOptions.Default with { Presentation = ModalPresentationMode.Overlay, MinWidth = 300.0 },
			};

			TestDialogView? view = null;

			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => view = new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner, options);
			var first = new TestDialogViewModel();
			var second = new TestDialogViewModel();

			Task<string> shownWithTheDefault = service.ShowAsync(new TestDialogViewModel(), first);

			Assert.AreEqual(300.0, DialogTestHelpers.WindowOfView(view!).MinWidth, "A tool window takes the size of the default options.");

			Task<string> shownWithItsOwn = service.ShowAsync(new TestDialogViewModel(), second, DialogOptions.Default with { MinWidth = 120.0 });

			Assert.AreEqual(120.0, DialogTestHelpers.WindowOfView(view!).MinWidth, "The options of the call replace the default options.");

			Assert.IsTrue(service.Close(first));
			Assert.IsTrue(service.Close(second));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(shownWithTheDefault));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(shownWithItsOwn));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void CloseAll_EndsTheDialogsOfAnOwnerAndOfItsDialogs_WithNoVeto_CancelsTheirWork_AndLeavesOtherOwnersAlone()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			var locator = new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
			DialogService service = DialogTestHelpers.CreateService(locator, owner);
			var session = new TestDialogViewModel();
			var otherSession = new TestDialogViewModel();
			var first = new TestDialogViewModel { AllowsClose = false };
			var nested = new TestDialogViewModel { AllowsClose = false };
			var tool = new TestDialogViewModel();
			var ofOther = new TestDialogViewModel();

			Task<string> firstResult = service.ShowDialogAsync(session, first, s_overlay);
			Task<string> nestedResult = service.ShowDialogAsync(first, nested, s_overlay);
			Task<string> toolResult = service.ShowAsync(session, tool);
			Task<string> otherResult = service.ShowDialogAsync(otherSession, ofOther, s_overlay);

			using IDisposable busy = first.Work();

			CancellationToken token = first.CurrentToken;

			Assert.AreEqual(3, service.CloseAll(session));

			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(firstResult));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(nestedResult));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(toolResult));

			Assert.IsTrue(token.IsCancellationRequested, "The busy work of a dialog that the session ends stops.");
			Assert.AreEqual(0, first.CanCloseCalls + nested.CanCloseCalls + tool.CanCloseCalls, "The end of a session asks no veto.");
			Assert.AreEqual(1, first.ClosedCalls);
			Assert.AreEqual(1, nested.ClosedCalls);
			Assert.AreEqual(1, tool.ClosedCalls);

			Assert.IsFalse(otherResult.IsCompleted, "A dialog of another owner stays open.");
			Assert.AreEqual(0, service.CloseAll(session), "Nothing is left to end.");

			Assert.AreEqual(1, service.CloseAll(otherSession));
			Assert.AreEqual(TestDialogViewModel.DismissedText, DialogTestHelpers.Await(otherResult));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void CloseAll_RefusesANullOwner_AndEndsNothingForAnOwnerThatOpenedNoDialog()
	{
		Window owner = DialogTestHelpers.ShowOwner();

		try
		{
			DialogService service = DialogTestHelpers.CreateService(Locator(), owner);

			Assert.ThrowsExactly<ArgumentNullException>(() => service.CloseAll(null!));
			Assert.AreEqual(0, service.CloseAll(new TestDialogViewModel()));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheDefaultOptionsOfTheService_RefuseNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DialogServiceOptions.Default with { Dialog = null! });
	}

	private static Exception ShowThatFails(DialogService service, TestDialogViewModel dialog, DialogOptions options, Window owner)
	{
		try
		{
			Task<string> task = service.ShowDialogAsync(new TestDialogViewModel(), dialog, options);

			DialogTestHelpers.Pump(owner);

			Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)) || task.IsFaulted, "The dialog neither opened nor failed.");

			throw new AssertFailedException("The dialog showed instead of failing.");
		}
		catch (AggregateException exception)
		{
			return exception.InnerException ?? exception;
		}
		catch (InvalidOperationException exception)
		{
			return exception;
		}
		catch (ArgumentException exception)
		{
			return exception;
		}
	}

	private static DialogViewLocator Locator() => new DialogViewLocator().Register<TestDialogViewModel>(() => new TestDialogView());
}
