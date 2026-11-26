#if AVALONIA
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies what an overlay does to its owner and to the focus, from one source: it dims the owner, takes the content
/// behind it out of reach until the last overlay closes, starts the focus where the content asks, and gives it back.
/// </summary>
[STATestClass]
public sealed class ModalOverlayTests
{
	[TestMethod]
	public void TheOverlay_DisablesTheContentOfTheOwner_SoAutomationCannotReachItUntilTheModalAnswers()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var behind = new Button();

			owner.Content = behind;

			Assert.IsTrue(ModalTestHelpers.IsEnabled(behind));

			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			Assert.IsFalse(ModalTestHelpers.IsEnabled(behind));
			Assert.IsTrue(ModalTestHelpers.IsEnabled(panel.AcceptButton));

			ModalTestHelpers.Click(panel.AcceptButton);

			Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(result));
			Assert.IsTrue(ModalTestHelpers.IsEnabled(behind));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_LeavesAContentThatTheHostHadDisabled_Disabled()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var behind = new Button { IsEnabled = false };

			owner.Content = behind;

			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			ModalTestHelpers.Click(panel.CancelButton);

			_ = ModalTestHelpers.Await(result);

			Assert.IsFalse(ModalTestHelpers.IsEnabled(behind));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TwoOverlaysOfOneOwner_GiveTheContentBackOnlyWhenTheLastOneCloses()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var behind = new Button();

			owner.Content = behind;

			Task<string> first = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out ModalSession<string> firstSession);
			Task<string> second = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out ModalSession<string> secondSession);

			Assert.HasCount(2, ModalTestHelpers.OverlaysIn(owner));
			Assert.IsFalse(ModalTestHelpers.IsEnabled(behind));

			Assert.IsTrue(firstSession.TryComplete("first"));

			Assert.AreEqual("first", ModalTestHelpers.Await(first));
			Assert.HasCount(1, ModalTestHelpers.OverlaysIn(owner));
			Assert.IsFalse(ModalTestHelpers.IsEnabled(behind), "The second overlay still covers the content.");

			Assert.IsTrue(secondSession.TryComplete("second"));

			Assert.AreEqual("second", ModalTestHelpers.Await(second));
			Assert.IsEmpty(ModalTestHelpers.OverlaysIn(owner));
			Assert.IsTrue(ModalTestHelpers.IsEnabled(behind));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_DimsTheOwnerWithTheKeyOfTheTheme()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.AreEqual(0x59, ModalTestHelpers.AlphaOf(overlay.Background));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_TakesTheBrushOfItsKey_FromTheResourcesOfTheOwner()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			owner.Resources[ModalResourceKeys.ModalOverlayBackground] = ModalTestHelpers.CreateBrush(alpha: 0x34);

			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.AreEqual(0x34, ModalTestHelpers.AlphaOf(overlay.Background));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheFrameOfTheOverlay_HasNoCornerRadius_UntilAThemeSetsOne()
	{
		var overlay = new ModalOverlay();

		Assert.AreEqual(0.0, overlay.CornerRadius.TopLeft);
		Assert.AreEqual(0.0, overlay.CornerRadius.BottomRight);

		overlay.CornerRadius = new CornerRadius(6.0);

		Assert.AreEqual(6.0, overlay.CornerRadius.TopLeft);
	}

	[TestMethod]
	public void HasCaption_FollowsWhetherTheCaptionHoldsText()
	{
		var overlay = new ModalOverlay();

		Assert.IsFalse(overlay.HasCaption);

		overlay.Caption = "Confirm";
		Assert.IsTrue(overlay.HasCaption);

		overlay.Caption = string.Empty;
		Assert.IsFalse(overlay.HasCaption);
	}

	[TestMethod]
	public void TheOverlay_ReportsADialogNamedByItsCaptionToAutomation()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

#if AVALONIA
			AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(overlay);
#else
			AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(overlay);
#endif // AVALONIA

			Assert.AreEqual("Confirm", peer.GetName());
			Assert.AreEqual(AutomationControlType.Window, peer.GetAutomationControlType());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheFocus_StartsWhereTheContentAsksForIt()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session) { FocusesField = true };

			_ = ModalTestHelpers.Show(owner, panel, session, caption: null, ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			Assert.AreEqual(1, panel.FocusRequests);
			Assert.AreSame(panel.Field, ModalTestHelpers.FocusedElementOf(owner));

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheFocus_StartsAtTheDefaultButton_WhenTheContentTakesNone()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out ModalSession<string> session);

			Assert.AreEqual(1, panel.FocusRequests);
			Assert.AreSame(panel.AcceptButton, ModalTestHelpers.FocusedElementOf(owner));

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheFocus_StartsAtTheOverlayItself_WhenTheContentTakesNoneAndNoButtonHasTheDefaultRole()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<int>(dismissedResult: 0);
			var content = new StackPanel();

			content.Children.Add(new TextBox());
			content.Children.Add(new Button());

			_ = ModalTestHelpers.Show(owner, content, session, caption: null, ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			Assert.AreSame(ModalTestHelpers.OverlaysIn(owner).Single(), ModalTestHelpers.FocusedElementOf(owner));

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheFocus_ReturnsToTheElementThatHadItBeforeTheModal()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var before = new TextBox();

			owner.Content = before;

#if AVALONIA
			global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
#endif // AVALONIA

			_ = before.Focus();

			Assert.AreSame(before, ModalTestHelpers.FocusedElementOf(owner), "The test sets up the focus it expects back.");

			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			Assert.AreNotSame(before, ModalTestHelpers.FocusedElementOf(owner));

			ModalTestHelpers.Click(panel.CancelButton);

			_ = ModalTestHelpers.Await(result);

			Assert.AreSame(before, ModalTestHelpers.FocusedElementOf(owner));
		}
		finally
		{
			owner.Close();
		}
	}
}
