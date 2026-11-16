#if AVALONIA
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the two presentations of a box from one source: the window and the overlay show one content and answer
/// by one path, so the same button, key or close gives the same outcome in both, and the overlay dims, cycles Tab,
/// reports a dialog and removes itself when it answers.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresentationTests
{
	private static readonly MessageBoxButton<MessageBoxOutcome>[] s_yesNoCancel =
	[
		new("Yes", MessageBoxOutcome.Yes, MessageBoxButtonRoles.Default),
		new("No", MessageBoxOutcome.No),
		new("Cancel", MessageBoxOutcome.Cancel, MessageBoxButtonRoles.Cancel),
	];

	[TestMethod]
	[DataRow(MessageBoxPresentationMode.Window)]
	[DataRow(MessageBoxPresentationMode.Overlay)]
	public void ABox_AnswersTheOutcomeOfTheButtonThatIsClicked_InEveryPresentation(MessageBoxPresentationMode mode)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, mode, out MessageBoxContent content);

			MessageBoxWindowTestHelpers.Click(content.Buttons[1]);

			Assert.AreEqual(MessageBoxOutcome.No, MessageBoxWindowTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(MessageBoxPresentationMode.Window)]
	[DataRow(MessageBoxPresentationMode.Overlay)]
	public void ABox_AnswersTheCancelButton_WhenTheCancelKeyIsUsed_InEveryPresentation(MessageBoxPresentationMode mode)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, mode, out MessageBoxContent content);

			Assert.IsTrue(content.TryCancel());

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxWindowTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheWindowPresentation_ShowsTheContentInAWindowOfItsOwn()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, MessageBoxPresentationMode.Window, out MessageBoxContent content);

			Assert.IsNotNull(MessageBoxWindowTestHelpers.WindowOf(content));
			Assert.IsEmpty(MessageBoxWindowTestHelpers.OverlaysIn(owner));

			MessageBoxWindowTestHelpers.WindowOf(content)!.Close();

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxWindowTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlayPresentation_ShowsTheContentInTheOwnerAndRemovesItselfWhenItAnswers()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, MessageBoxPresentationMode.Overlay, out MessageBoxContent content);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.IsNull(MessageBoxWindowTestHelpers.WindowOf(content));
			Assert.AreSame(content, overlay.Content);
			Assert.AreEqual("Unsaved changes", overlay.Caption);

			MessageBoxWindowTestHelpers.Click(content.Buttons[0]);

			Assert.AreEqual(MessageBoxOutcome.Yes, MessageBoxWindowTestHelpers.Await(outcome));
			Assert.IsEmpty(MessageBoxWindowTestHelpers.OverlaysIn(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_DisablesTheContentOfTheOwner_SoAutomationCannotReachItUntilTheBoxAnswers()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			var behind = new Button();

			owner.Content = behind;

			Assert.IsTrue(IsEnabled(behind));

			Task<MessageBoxOutcome> outcome = Present(owner, MessageBoxPresentationMode.Overlay, out MessageBoxContent content);

			Assert.IsFalse(IsEnabled(behind));
			Assert.IsTrue(IsEnabled(content.Buttons[0]));

			MessageBoxWindowTestHelpers.Click(content.Buttons[0]);

			Assert.AreEqual(MessageBoxOutcome.Yes, MessageBoxWindowTestHelpers.Await(outcome));
			Assert.IsTrue(IsEnabled(behind));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_DimsTheOwnerWithTheKeyOfTheTheme()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = Present(owner, MessageBoxPresentationMode.Overlay, out MessageBoxContent content);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.AreEqual(0x59, AlphaOf(overlay.Background));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_HasCaptionFollowsWhetherTheCaptionHoldsText()
	{
		MessageBoxOverlay overlay = new();

		Assert.IsFalse(overlay.HasCaption);

		overlay.Caption = "Unsaved changes";
		Assert.IsTrue(overlay.HasCaption);

		overlay.Caption = string.Empty;
		Assert.IsFalse(overlay.HasCaption);
	}

	[TestMethod]
	public void TheOverlay_ReportsADialogNamedByItsCaptionToAutomation()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = Present(owner, MessageBoxPresentationMode.Overlay, out _);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

#if AVALONIA
			AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(overlay);
#else
			AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(overlay);
#endif // AVALONIA

			Assert.AreEqual("Unsaved changes", peer.GetName());
			Assert.AreEqual(AutomationControlType.Window, peer.GetAutomationControlType());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_AnswersEscapeAsTheCancelButtonDoes_AndSwallowsEveryOtherKey()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, MessageBoxPresentationMode.Overlay, out _);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(overlay, Key.F5), "A key that no element uses stays in the box.");
			Assert.IsFalse(outcome.IsCompleted);

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxWindowTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(Key.A)]
	[DataRow(Key.D5)]
	[DataRow(Key.Space)]
	[DataRow(Key.Back)]
	[DataRow(Key.Left)]
	[DataRow(Key.OemComma)]
	public void TheOverlay_LetsTheKeysThatTypeAndMoveTheFocusTakeTheirCourse(Key key)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = Present(owner, MessageBoxPresentationMode.Overlay, out _);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.IsFalse(
				MessageBoxWindowTestHelpers.RaiseKey(overlay, key),
				"An engine needs the key unhandled to type the text and to move the focus."
			);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_AnswersEnterAsTheDefaultButtonDoes()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, MessageBoxPresentationMode.Overlay, out _);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(overlay, Key.Enter));

			Assert.AreEqual(MessageBoxOutcome.Yes, MessageBoxWindowTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_OfASetWithNoCancelButton_StaysOpenOnEscape()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = MessageBoxWindowTestHelpers.PresentAsync(
				owner,

				options: MessageBoxWindowOptions.Default with
				{
					Presentation = MessageBoxPresentationMode.Overlay,
				},

				buttons: MessageBoxButtonFactory.Create(MessageBoxButtons.YesNo),
				content: out _
			);

			MessageBoxOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(overlay, Key.Escape));
			Assert.IsFalse(outcome.IsCompleted);
			Assert.HasCount(1, MessageBoxWindowTestHelpers.OverlaysIn(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_FollowsTheThemeThroughItsKeys()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = MessageBoxWindowTestHelpers.PresentAsync(
				owner,

				options: MessageBoxWindowOptions.Default with
				{
					Presentation = MessageBoxPresentationMode.Overlay,
					ConfigureContent = content => content.Resources[MessageBoxResourceKeys.MessageBoxContentBackground] = ColorBrush(),
				},

				buttons: s_yesNoCancel,
				out MessageBoxContent content
			);

			Assert.AreEqual(0x12, ColorOf(content.Background).G);
		}
		finally
		{
			owner.Close();
		}
	}

	private static Task<MessageBoxOutcome> Present(Window owner, MessageBoxPresentationMode mode, out MessageBoxContent content)
	{
		return MessageBoxWindowTestHelpers.PresentAsync(
			owner,

			options: MessageBoxWindowOptions.Default with
			{
				Presentation = mode,
			},

			buttons: s_yesNoCancel,
			out content
		);
	}

	// Whether the element takes input, which an ancestor that is disabled takes away.
	private static bool IsEnabled(Control element)
	{
#if AVALONIA
		return element.IsEffectivelyEnabled;
#else
		return element.IsEnabled;
#endif // AVALONIA
	}

	private static byte AlphaOf(object? brush)
	{
#if AVALONIA
		return ((global::Avalonia.Media.ISolidColorBrush)brush!).Color.A;
#else
		return ((System.Windows.Media.SolidColorBrush)brush!).Color.A;
#endif // AVALONIA
	}

	private static object ColorBrush()
	{
#if AVALONIA
		return new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.FromRgb(0x34, 0x12, 0x56));
#else
		return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x34, 0x12, 0x56));
#endif // AVALONIA
	}

#if AVALONIA
	private static global::Avalonia.Media.Color ColorOf(global::Avalonia.Media.IBrush? brush) =>
		((global::Avalonia.Media.ISolidColorBrush)brush!).Color;
#else
	private static System.Windows.Media.Color ColorOf(System.Windows.Media.Brush? brush) => ((System.Windows.Media.SolidColorBrush)brush!).Color;
#endif // AVALONIA
}
