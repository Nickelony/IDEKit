#if AVALONIA
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the keys of an overlay from one source: Enter and Escape answer by the role of a button, a key that no element
/// used stays in the modal, and the keys that type text and move the focus take their normal course.
/// </summary>
[STATestClass]
public sealed class ModalKeyTests
{
	[TestMethod]
	public void Escape_ClicksTheButtonWithTheCancelRole_AndEveryOtherKeyThatNoElementUsedStaysInTheModal()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.F5), "A key that no element uses stays in the modal.");
			Assert.IsFalse(result.IsCompleted);

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual(TestModalPanel.Canceled, ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AButtonThatCarriesItsAnswerAsACommand_RunsTheCommandWhenAKeyClicksIt()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>(dismissedResult: "dismissed");
			var command = new TestCommand(() => session.TryComplete("by command"));
			var cancel = new Button { Content = "Cancel", Command = command };
			var accept = new Button { Content = "Accept", Command = new TestCommand(() => session.TryComplete("accepted by command")) };

			ModalButtonBehavior.SetRoles(cancel, ModalButtonRoles.Cancel);
			ModalButtonBehavior.SetRoles(accept, ModalButtonRoles.Default);

			Task<string> result = ModalTestHelpers.Show(
				owner,
				new StackPanel { Children = { accept, cancel } },
				session,
				caption: "Command",
				ModalTestHelpers.Options(ModalPresentationMode.Overlay)
			);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual("by command", ModalTestHelpers.Await(result));
			Assert.AreEqual(1, command.Runs);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_RunsTheCommandOfTheDefaultButton()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>(dismissedResult: "dismissed");
			var command = new TestCommand(() => session.TryComplete("accepted by command"));
			var accept = new Button { Content = "Accept", Command = command };
			var cancel = new Button { Content = "Cancel", Command = new TestCommand(() => session.TryComplete("by cancel")) };

			ModalButtonBehavior.SetRoles(accept, ModalButtonRoles.Default);
			ModalButtonBehavior.SetRoles(cancel, ModalButtonRoles.Cancel);

			Task<string> result = ModalTestHelpers.Show(
				owner,
				new StackPanel { Children = { accept, cancel } },
				session,
				caption: "Command",
				ModalTestHelpers.Options(ModalPresentationMode.Overlay)
			);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Enter));

			Assert.AreEqual("accepted by command", ModalTestHelpers.Await(result));
			Assert.AreEqual(1, command.Runs);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(Key.Enter, ModalButtonRoles.Default)]
	[DataRow(Key.Escape, ModalButtonRoles.Cancel)]
	public void AKey_RunsNoCommandThatCannotExecute_EvenWhenTheButtonStillLooksEnabled(Key key, ModalButtonRoles roles)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>(dismissedResult: "dismissed");

			// The command never raises its change, so the button stays enabled after the command stops being able to run.
			var command = new TestCommand(() => session.TryComplete("by command"));
			var button = new Button { Content = "Answer", Command = command };

			ModalButtonBehavior.SetRoles(button, roles);

			Task<string> result = ModalTestHelpers.Show(owner, new StackPanel { Children = { button } }, session, caption: "Command", ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			command.CanRun = false;

			_ = ModalTestHelpers.RaiseKey(overlay, key);

			Assert.AreEqual(0, command.Runs);
			Assert.IsFalse(result.IsCompleted);

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

#if !AVALONIA
	[TestMethod]
	public void AButtonWithARoutedCommand_RunsItThroughItsTarget_WhenAKeyClicksIt()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>(dismissedResult: "dismissed");
			var routed = new RoutedCommand("Answer", typeof(ModalKeyTests));
			var cancel = new Button { Content = "Cancel", Command = routed };
			var panel = new StackPanel { Children = { cancel } };
			var executed = 0;

			panel.CommandBindings.Add(
				new CommandBinding(
					routed,
					(_, _) =>
					{
						executed++;
						_ = session.TryComplete("by routed command");
					},
					(_, e) => e.CanExecute = true
				)
			);

			ModalButtonBehavior.SetRoles(cancel, ModalButtonRoles.Cancel);

			Task<string> result = ModalTestHelpers.Show(owner, panel, session, caption: "Routed", ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			// A routed command finds its binding once the button is in the tree, and the button enables itself on the next requery.
			CommandManager.InvalidateRequerySuggested();
			ModalTestHelpers.Pump(owner);

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual("by routed command", ModalTestHelpers.Await(result));
			Assert.AreEqual(1, executed);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AButtonWithARoutedCommandThatCannotExecute_AnswersNoKey()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>(dismissedResult: "dismissed");
			var routed = new RoutedCommand("Answer", typeof(ModalKeyTests));
			var accept = new Button { Content = "Accept", Command = routed };
			var panel = new StackPanel { Children = { accept } };
			var executed = 0;

			panel.CommandBindings.Add(new CommandBinding(routed, (_, _) => executed++, (_, e) => e.CanExecute = false));

			ModalButtonBehavior.SetRoles(accept, ModalButtonRoles.Default);

			Task<string> result = ModalTestHelpers.Show(owner, panel, session, caption: "Routed", ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			_ = ModalTestHelpers.RaiseKey(overlay, Key.Enter);

			Assert.AreEqual(0, executed);
			Assert.IsFalse(result.IsCompleted);

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}
#endif // !AVALONIA

	[TestMethod]
	[DataRow(Key.A)]
	[DataRow(Key.D5)]
	[DataRow(Key.Space)]
	[DataRow(Key.Back)]
	[DataRow(Key.Left)]
	[DataRow(Key.OemComma)]
	public void TheKeysThatTypeAndMoveTheFocus_TakeTheirCourse(Key key)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsFalse(
				ModalTestHelpers.RaiseKey(overlay, key),
				"An engine needs the key unhandled to type the text and to move the focus."
			);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_ClicksTheButtonWithTheDefaultRole()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out _, out _);

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Enter));

			Assert.AreEqual(TestModalPanel.Accepted, ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_ClicksTheFocusedButton_BeforeTheDefaultOne()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			_ = panel.OtherButton.Focus();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(panel.OtherButton, Key.Enter));

			Assert.AreEqual(TestModalPanel.Other, ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void Enter_AsksTheContentToRefreshBeforeItClicksTheDefaultButton_InEveryPresentation(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, mode, out TestModalPanel panel, out ModalSession<string> session);

			Assert.AreEqual(0, panel.AcceptingCalls);

			_ = ModalTestHelpers.RaiseKey(ModalTestHelpers.RootOf(owner, panel), Key.Enter);

			Assert.AreEqual(1, panel.AcceptingCalls);

			_ = session.TryDismiss();
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void Enter_LeavesTheContentAloneInATextBoxThatAcceptsReturn_InEveryPresentation(ModalPresentationMode mode)
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			_ = ModalTestHelpers.Present(owner, mode, out TestModalPanel panel, out ModalSession<string> session);

			panel.Field.AcceptsReturn = true;

			_ = panel.Field.Focus();

			_ = ModalTestHelpers.RaiseKey(panel.Field, Key.Enter);

			Assert.AreEqual(0, panel.AcceptingCalls, "The key belongs to the text box, so the default button is not about to answer.");

			_ = session.TryDismiss();
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_AnswersNothing_WhileTheDefaultButtonIsDisabled()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			panel.AcceptButton.IsEnabled = false;

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			_ = ModalTestHelpers.RaiseKey(overlay, Key.Enter);

			Assert.IsFalse(result.IsCompleted);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Escape_AnswersNothing_WhenNoButtonHasTheCancelRole()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session, cancelRoles: ModalButtonRoles.None);

			Task<string> result = ModalTestHelpers.Show(owner, panel, session, caption: null, ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Escape));
			Assert.IsFalse(result.IsCompleted);
			Assert.HasCount(1, ModalTestHelpers.OverlaysIn(owner));

			Assert.IsTrue(session.TryDismiss());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void AButtonWithBothRoles_AnswersEnterAndEscape()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			var session = new ModalSession<string>("dismissed");
			var panel = new TestModalPanel(session, cancelRoles: ModalButtonRoles.Default | ModalButtonRoles.Cancel);

			// The cancel button comes after the accept button, so it answers Escape alone and the first default one answers Enter.
			Task<string> result = ModalTestHelpers.Show(owner, panel, session, caption: null, ModalTestHelpers.Options(ModalPresentationMode.Overlay));

			ModalOverlay overlay = ModalTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(ModalTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual(TestModalPanel.Canceled, ModalTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void Enter_IsLeftToATextBoxThatAcceptsReturn()
	{
		Window owner = ModalTestHelpers.ShowOwner();

		try
		{
			Task<string> result = ModalTestHelpers.Present(owner, ModalPresentationMode.Overlay, out TestModalPanel panel, out _);

			panel.Field.AcceptsReturn = true;

			_ = panel.Field.Focus();

			_ = ModalTestHelpers.RaiseKey(panel.Field, Key.Enter);

			Assert.IsFalse(result.IsCompleted, "A text box that accepts Return keeps its Enter.");
		}
		finally
		{
			owner.Close();
		}
	}

	private sealed class TestCommand(Action run) : ICommand
	{
		public int Runs { get; private set; }

		public bool CanRun { get; set; } = true;

		public event EventHandler? CanExecuteChanged
		{
			add { }
			remove { }
		}

		public bool CanExecute(object? parameter) => CanRun;

		public void Execute(object? parameter)
		{
			Runs++;
			run();
		}
	}
}
