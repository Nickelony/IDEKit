#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the two presentations of a modal from one source: the window and the overlay show the same content and answer
/// through the same session, so the same button or close gives the same answer in both.
/// </summary>
[STATestClass]
public sealed class ModalPresenterTests
{
	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void TheSession_AnswersTheResultOfTheContent_AndTheModalClosesAfterIt(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, mode, out TestModalPanel panel, out ModalSession<string> session);

			ModalTestHelpers.Click(panel.OtherButton);

			Assert.AreEqual(TestModalPanel.Other, ModalTestHelpers.Await(result));
			Assert.AreEqual(ModalOutcome.Completed, session.Outcome);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheWindowPresentation_ShowsTheContentInAWindowOfItsOwnWithTheCaptionAsItsTitle()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Window, out TestModalPanel panel, out _);

			Window? window = ModalTestHelpers.WindowOf(panel);

			Assert.IsNotNull(window);
			Assert.AreNotSame(owner, window);
			Assert.AreEqual("Confirm", window.Title);
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));

			window.Close();

			Assert.AreEqual("dismissed", ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AWindowThatTheUserClosesBeforeTheContentAnswers_DismissesTheSession()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(
				owner,
				ModalPresentationMode.Window,
				out TestModalPanel panel,
				out ModalSession<string> session,
				dismissedResult: "closed"
			);

			ModalTestHelpers.WindowOf(panel)!.Close();

			Assert.AreEqual("closed", ModalTestHelpers.Await(result));
			Assert.AreEqual(ModalOutcome.Dismissed, session.Outcome);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AWindow_ClosesWhenTheContentCompletesTheSession()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Window, out TestModalPanel panel, out ModalSession<string> session);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			Assert.IsTrue(window.IsVisible);

			Assert.IsTrue(session.TryComplete("done"));

			Assert.IsFalse(window.IsVisible);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ASessionThatEndsOnAnotherThread_ClosesTheModalOnTheThreadOfTheOwner(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, mode, out TestModalPanel panel, out ModalSession<string> session);

			Window? window = ModalTestHelpers.WindowOf(panel);

			Task<bool> worker = Task.Run(() => session.TryComplete("from a worker"));

			Assert.IsTrue(worker.Wait(TimeSpan.FromSeconds(5.0)), "The worker did not return.");
			Assert.IsTrue(worker.Result, "The call of the worker threw.");

			ModalTestHelpers.Pump(owner);

			Assert.AreEqual("from a worker", ModalTestHelpers.Await(result));

			if (window is not null)
				Assert.IsFalse(window.IsVisible);
			else
				Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheCanCloseOption_KeepsAWindowOpenThatTheUserCloses_ButNeverOneWhoseSessionEnded()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			bool allowed = false;
			int asked = 0;

			Task<string> result = ModalTestHelpers.Present(
				owner,
				ModalPresentationMode.Window,
				out TestModalPanel panel,
				out ModalSession<string> session,
				options: ModalTestHelpers.Options(ModalPresentationMode.Window) with
				{
					CanClose = () =>
					{
						asked++;
						return allowed;
					},
				}
			);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			window.Close();

			Assert.AreEqual(1, asked);
			Assert.IsTrue(window.IsVisible, "The host refused the close.");
			Assert.IsFalse(session.IsEnded);

			allowed = true;

			window.Close();

			Assert.AreEqual("dismissed", ModalTestHelpers.Await(result));
			Assert.AreEqual(ModalOutcome.Dismissed, session.Outcome);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheCanCloseOption_IsNotAskedWhenTheContentAnswers_OrWhenTheOwnerCloses()
	{
		Window answered = ModalTestHelpers.ShowOwner();
		Window closing = ModalTestHelpers.ShowOwner();

		try
		{
			int asked = 0;

			ModalOptions options = ModalTestHelpers.Options(ModalPresentationMode.Window) with
			{
				CanClose = () =>
				{
					asked++;
					return false;
				},
			};

			Task<string> first = ModalTestHelpers.Present(answered, ModalPresentationMode.Window, out TestModalPanel panel, out _, options: options);

			ModalTestHelpers.Click(panel.AcceptButton);

			Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(first));
			Assert.IsFalse(ModalTestHelpers.WindowOf(panel)!.IsVisible);

			Task<string> second = ModalTestHelpers.Present(
				closing,
				ModalPresentationMode.Window,
				out TestModalPanel other,
				out ModalSession<string> otherSession,
				options: options
			);

			closing.Close();

			Assert.AreEqual("dismissed", ModalTestHelpers.Await(second));
			Assert.AreEqual(ModalOutcome.Dismissed, otherSession.Outcome);
			Assert.IsFalse(ModalTestHelpers.WindowOf(other)!.IsVisible, "A window does not outlive its owner, whatever the host asked.");
		}
		finally
		{
			answered.Close();
		}
	}

	[TestMethod]
	public void AnOverlay_DismissesItsSession_WhenItsOwnerCloses()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		Task<string> result = ModalTestHelpers.Present(
			owner,
			ModalPresentationMode.Overlay,
			out _,
			out ModalSession<string> session,
			dismissedResult: "owner closed"
		);

		owner.Close();

		Assert.AreEqual("owner closed", ModalTestHelpers.Await(result));
		Assert.AreEqual(ModalOutcome.Dismissed, session.Outcome);
	}

	[TestMethod]
	public void AModalWindow_ReturnsAPendingTask_AndAnswersWhileTheDialogIsOpen()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session);
			bool? shownInTheLoop = null;
			bool? pendingInTheLoop = null;

			Task<string> result = ModalTestHelpers.Show(
				owner,
				panel,
				session,
				caption: "Confirm",
				ModalTestHelpers.Options(ModalPresentationMode.Window, isModal: true)
			);

			Assert.IsFalse(result.IsCompleted, "ShowAsync returns before the dialog ends.");

			ModalTestHelpers.RunInModalLoop(
				owner,
				() =>
				{
					shownInTheLoop = ModalTestHelpers.WindowOf(panel)?.IsVisible;
					pendingInTheLoop = !result.IsCompleted;

					_ = session.TryComplete("answered");
				}
			);

			Assert.IsTrue(shownInTheLoop, "The dialog is on screen while it waits for its answer.");
			Assert.IsTrue(pendingInTheLoop);
			Assert.AreEqual("answered", ModalTestHelpers.Await(result));
			Assert.IsFalse(ModalTestHelpers.WindowOf(panel)!.IsVisible);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlayPresentation_ShowsTheContentInTheOwnerAndRemovesItselfWhenTheSessionEnds()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.AreSame(panel, overlay.Content);
			Assert.AreEqual("Confirm", overlay.Caption);
			Assert.IsNull(ModalTestHelpers.WindowOf(overlay), "An overlay opens no window.");

			ModalTestHelpers.Click(panel.AcceptButton);

			Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(result));
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_ClosesWhenTheSessionIsDismissed()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(
				owner,
				ModalPresentationMode.Overlay,
				out _,
				out ModalSession<string> session,
				dismissedResult: "gone"
			);

			Assert.IsTrue(session.TryDismiss());

			Assert.AreEqual("gone", ModalTestHelpers.Await(result));
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ASessionThatHasEnded_ShowsNothingAndReturnsItsResult()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");

			Assert.IsTrue(session.TryComplete("early"));

			Task<string> result = ModalTestHelpers.Show(
				owner,
				new Border(),
				session,
				caption: null,
				ModalTestHelpers.Options(ModalPresentationMode.Overlay)
			);

			Assert.AreEqual("early", ModalTestHelpers.Await(result));
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
			Assert.IsEmpty(owner.OwnedWindows);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ASessionThatIsShownTwice_ShowsTwoSurfaces_AndItsOneAnswerClosesBoth(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> first = ModalTestHelpers.Present(owner, mode, out TestModalPanel panel, out ModalSession<string> session);

			var secondPanel = new TestModalPanel(session);

			Task<string> second = ModalTestHelpers.Show(owner, secondPanel, session, caption: "Again", ModalTestHelpers.Options(mode));

			Assert.AreSame(session.Completion, first);
			Assert.AreSame(session.Completion, second);

			ModalTestHelpers.Click(panel.AcceptButton);

			Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(first));

			if (mode == ModalPresentationMode.Window)
			{
				Assert.IsFalse(ModalTestHelpers.WindowOf(panel)!.IsVisible);
				Assert.IsFalse(ModalTestHelpers.WindowOf(secondPanel)!.IsVisible);
			}
			else
			{
				Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
			}
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ShowAsync_RejectsNullContentAndANullSession()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ModalPresenter.ShowAsync(owner: null, content: null!, new ModalSession<int>(0)));
		Assert.ThrowsExactly<ArgumentNullException>(() => ModalPresenter.ShowAsync<int>(owner: null, new Border(), session: null!));
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void TheOpenedHook_RunsOnceTheModalShows_InEveryPresentation(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			int calls = 0;

			Task<string> result = ModalTestHelpers.Present(
				owner,
				mode,
				out TestModalPanel panel,
				out _,
				options: ModalTestHelpers.Options(mode) with
				{
					Opened = () => calls++,
				}
			);

#if AVALONIA
			global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
#else
			owner.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
#endif // AVALONIA

			Assert.AreEqual(1, calls);

			ModalTestHelpers.Click(panel.CancelButton);

			Assert.AreEqual(TestModalPanel.Canceled, ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void AnOpenedHookThatThrows_ReachesTheCaller_AndLeavesNoTraceOfTheModal(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var behind = new Button();

			owner.Content = behind;

			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session);

			ModalOptions throwing = ModalTestHelpers.Options(mode) with
			{
				Opened = () => throw new InvalidOperationException("The hook failed."),
			};

			Assert.ThrowsExactly<InvalidOperationException>(() => ModalTestHelpers.Show(owner, panel, session, caption: "Confirm", throwing));

			Assert.IsFalse(session.IsEnded, "A modal that failed to show does not answer.");
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
			Assert.IsEmpty(owner.OwnedWindows);
			Assert.IsTrue(ModalTestHelpers.IsEnabled(behind), "The content behind the overlay is given back.");

			// The handlers of the failed attempt are gone, so the session ends without a trace of it and the next modal shows normally.
			Assert.IsTrue(session.TryComplete("answered"));

			Task<string> result = ModalTestHelpers.Present(owner, mode, out TestModalPanel next, out _);

			ModalTestHelpers.Click(next.AcceptButton);

			Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(result));
			Assert.IsTrue(ModalTestHelpers.IsEnabled(behind));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheContent_CanBeAnObjectThatTheDataTemplateOfTheHostGivesALook()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<int>(dismissedResult: 0);

			_ = ModalTestHelpers.Show(owner, content: "A model of the host", session, caption: null, ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.AreEqual("A model of the host", overlay.Content);

			Assert.IsTrue(session.TryComplete(1));
		}
		finally
		{
			owner.Close();
		}
	}
}
