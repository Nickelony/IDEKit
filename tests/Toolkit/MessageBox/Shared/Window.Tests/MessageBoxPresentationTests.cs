#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Input;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the two presentations of a box from one source: the window and the overlay show one content and answer
/// by one path, so the same button, key or close gives the same outcome in both, and the overlay removes itself when it
/// answers. The host that shows the content owns the rest of what the overlay does, and its tests cover it.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresentationTests
{
	private static readonly MessageBoxButton<MessageBoxOutcome>[] s_yesNoCancel =
	[
		new("Yes", MessageBoxOutcome.Yes, ModalButtonRoles.Default),
		new("No", MessageBoxOutcome.No),
		new("Cancel", MessageBoxOutcome.Cancel, ModalButtonRoles.Cancel),
	];

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ABox_AnswersTheOutcomeOfTheButtonThatIsClicked_InEveryPresentation(ModalPresentationMode mode)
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
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ABox_AnswersTheCancelButton_WhenTheCancelKeyIsUsed_InEveryPresentation(ModalPresentationMode mode)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, mode, out MessageBoxContent content);

			MessageBoxWindowTestHelpers.PressEscape(content);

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
			Task<MessageBoxOutcome> outcome = Present(owner, ModalPresentationMode.Window, out MessageBoxContent content);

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
			Task<MessageBoxOutcome> outcome = Present(owner, ModalPresentationMode.Overlay, out MessageBoxContent content);

			ModalOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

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
	public void TheOverlay_AnswersEscapeAsTheCancelButtonDoes()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxOutcome> outcome = Present(owner, ModalPresentationMode.Overlay, out _);

			ModalOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxWindowTestHelpers.Await(outcome));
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
			Task<MessageBoxOutcome> outcome = Present(owner, ModalPresentationMode.Overlay, out _);

			ModalOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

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
					Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
				},

				buttons: MessageBoxButtonFactory.Create(MessageBoxButtons.YesNo),
				content: out _
			);

			ModalOverlay overlay = MessageBoxWindowTestHelpers.OverlaysIn(owner).Single();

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
					Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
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

	private static Task<MessageBoxOutcome> Present(Window owner, ModalPresentationMode mode, out MessageBoxContent content)
	{
		return MessageBoxWindowTestHelpers.PresentAsync(
			owner,

			options: MessageBoxWindowOptions.Default with
			{
				Modal = ModalOptions.Default with { Presentation = mode },
			},

			buttons: s_yesNoCancel,
			out content
		);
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
