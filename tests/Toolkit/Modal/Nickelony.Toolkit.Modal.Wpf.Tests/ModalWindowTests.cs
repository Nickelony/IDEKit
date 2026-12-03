using System.Windows;
using System.Windows.Threading;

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
	public void AModalWindow_OpensFromTheDispatcher_AfterShowAsyncReturned()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session);

			_ = ModalTestHelpers.Show(
				owner,
				panel,
				session,
				caption: "Confirm",
				ModalTestHelpers.Options(ModalPresentationMode.Window, isModal: true)
			);

			Window window = ModalTestHelpers.WindowOf(panel)!;

			Assert.IsFalse(window.IsVisible, "The dialog opens from the dispatcher, not in the call.");

			ModalTestHelpers.RunInModalLoop(owner, () => _ = session.TryDismiss());

			Assert.IsFalse(window.IsVisible);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AModalWindowThatFailsToOpenAfterTheCall_ReachesTheCallerThroughTheTask()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session);

			Task<string> result = ModalTestHelpers.Show(
				owner,
				panel,
				session,
				caption: "Confirm",
				ModalTestHelpers.Options(ModalPresentationMode.Window, isModal: true) with
				{
					Opened = () => throw new InvalidOperationException("The hook failed."),
				}
			);

			Assert.IsFalse(result.IsCompleted);

			ModalTestHelpers.Pump(owner);

			AggregateException fault = Assert.ThrowsExactly<AggregateException>(() => result.Wait(TimeSpan.FromSeconds(5.0)));

			Assert.IsInstanceOfType<InvalidOperationException>(fault.InnerException);
			Assert.IsFalse(session.IsEnded);
			Assert.IsFalse(ModalTestHelpers.WindowOf(panel)!.IsVisible);
			Assert.IsEmpty(owner.OwnedWindows);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ASessionThatEndsBeforeTheModalWindowOpens_OpensNoWindow()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session);

			Task<string> result = ModalTestHelpers.Show(
				owner,
				panel,
				session,
				caption: "Confirm",
				ModalTestHelpers.Options(ModalPresentationMode.Window, isModal: true)
			);

			Assert.IsTrue(session.TryComplete("early"));

			ModalTestHelpers.Pump(owner);

			Assert.AreEqual("early", ModalTestHelpers.Await(result));
			Assert.IsFalse(ModalTestHelpers.WindowOf(panel)!.IsVisible);
			Assert.IsEmpty(owner.OwnedWindows);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Show_BlocksUntilTheWindowCloses_AndReturnsTheAnswer()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session);
			bool? shownInTheLoop = null;

			_ = owner.Dispatcher.BeginInvoke(
				DispatcherPriority.Background,
				() =>
				{
					shownInTheLoop = ModalTestHelpers.WindowOf(panel)?.IsVisible;

					_ = session.TryComplete("answered");
				}
			);

			string answer = ModalPresenter.Show(owner, panel, session, caption: "Confirm");

			Assert.AreEqual("answered", answer);
			Assert.IsTrue(shownInTheLoop, "The call waited for a window that was open.");
			Assert.IsTrue(session.Completion.IsCompleted);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Show_ReturnsTheResultOfASessionThatHadEnded_WithoutOpeningAWindow()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");

			Assert.IsTrue(session.TryComplete("early"));

			Assert.AreEqual("early", ModalPresenter.Show(owner, new TestModalPanel(session), session));
			Assert.IsEmpty(owner.OwnedWindows);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Show_RefusesAnOverlayAndAWindowThatIsNotModal()
	{
		var session = new ModalSession<string>("dismissed");
		var panel = new TestModalPanel(session);

		Assert.ThrowsExactly<InvalidOperationException>(() => ModalPresenter.Show(owner: null, panel, session, options: ModalTestHelpers.Options(ModalPresentationMode.Overlay)));
		Assert.ThrowsExactly<InvalidOperationException>(() => ModalPresenter.Show(owner: null, panel, session, options: ModalTestHelpers.Options(ModalPresentationMode.Window)));
		Assert.IsFalse(session.IsEnded);
	}

	[TestMethod]
	public void Show_RejectsNullContentAndANullSession()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ModalPresenter.Show(owner: null, content: null!, new ModalSession<int>(0)));
		Assert.ThrowsExactly<ArgumentNullException>(() => ModalPresenter.Show<int>(owner: null, new TestModalPanel(new ModalSession<string>("x")), session: null!));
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
}
