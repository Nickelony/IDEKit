using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Nickelony.Testing;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

/// <summary>
/// Verifies <see cref="ModalOptions.ShowActivated"/>: a window that is not modal and opens without activation leaves the window that was
/// active active and the keyboard focus where it was, a modal dialog that opens without activation disables its owner, and both take their
/// initial focus once the user activates them. The test windows send the activation messages to themselves, so no test moves the foreground
/// window of the user; the helper drops the messages by which Windows takes the keyboard focus from a window, so a test of a modal dialog
/// reads what the helper does not fake: whether the owner is enabled and whether the dialog is active.
/// </summary>
[STATestClass]
public sealed class ModalWindowActivationTests
{
	[TestMethod]
	public void AWindowThatIsNotModalAndOpensWithoutActivation_LeavesThePreviousWindowActiveAndItsFocusWhereItWas()
	{
		using var previous = new PreviousWindow();

		Snapshot snapshot = Open(previous, ModalOptions.Default with { ShowActivated = false, IsModal = false }, isModal: false);

		Assert.IsTrue(snapshot.IsPreviousActive, "The window that was active stays active.");
		Assert.IsTrue(snapshot.IsPreviousEnabled, "A window that is not modal leaves its owner usable.");
		Assert.IsFalse(snapshot.IsDialogActive, "The window is in front of its owner without being active.");
		Assert.IsFalse(snapshot.IsKeyboardFocusInDialog, "The keyboard focus does not move into the window.");
		Assert.IsTrue(snapshot.IsKeyboardFocusInPrevious, "The keyboard focus stays in the window that had it.");
	}

	[TestMethod]
	public void AModalDialogThatOpensWithoutActivation_DisablesItsOwner_AndStaysInactive()
	{
		using var previous = new PreviousWindow();

		Snapshot snapshot = Open(previous, ModalOptions.Default with { ShowActivated = false }, isModal: true);

		// A modal dialog disables the windows of the thread, and Windows takes the keyboard focus from a window it disables, so the keys of
		// the user go nowhere until the dialog is activated. The activation messages that the test helper sends hide the loss of the focus,
		// which is why this test reads the enabled state of the owner and not its focus.
		Assert.IsFalse(snapshot.IsPreviousEnabled, "The dialog disables its owner.");
		Assert.IsFalse(snapshot.IsDialogActive, "The dialog is in front of its owner without being active.");
		Assert.IsFalse(snapshot.IsKeyboardFocusInDialog, "The initial focus waits for the activation.");
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void ADialogThatOpensActivated_TakesTheFocusFromThePreviousWindow(bool isModal)
	{
		using var previous = new PreviousWindow();

		Snapshot snapshot = Open(previous, ModalOptions.Default with { IsModal = isModal }, isModal);

		Assert.IsTrue(snapshot.IsDialogActive);
		Assert.IsTrue(snapshot.IsKeyboardFocusInDialog);
		Assert.IsFalse(snapshot.IsKeyboardFocusInPrevious);
	}

	[TestMethod]
	public void ADialogThatOpenedWithoutActivation_TakesItsInitialFocusWhenTheUserActivatesIt()
	{
		using var previous = new PreviousWindow();

		Snapshot snapshot = Open(
			previous,
			ModalOptions.Default with
			{
				ShowActivated = false,
				IsModal = false,
			},
			isModal: false,
			whileOpen: dialog => TestWindowActivation.Activate(dialog)
		);

		Assert.IsTrue(snapshot.IsDialogActive, "The user activated the dialog.");
		Assert.IsTrue(snapshot.IsKeyboardFocusInDialog, "The initial focus goes to the dialog then.");
	}

	[TestMethod]
	public void AModalDialogThatOpenedWithoutActivation_TakesItsInitialFocusWhenTheUserActivatesIt()
	{
		using var previous = new PreviousWindow();

		Snapshot snapshot = Open(
			previous,
			ModalOptions.Default with { ShowActivated = false },
			isModal: true,
			whileOpen: dialog => TestWindowActivation.Activate(dialog)
		);

		Assert.IsTrue(snapshot.IsDialogActive, "The user activated the dialog.");
		Assert.IsTrue(snapshot.IsKeyboardFocusInDialog, "The initial focus goes to the dialog then.");
	}

	/// <summary>
	/// Opens a dialog that owns itself by the previous window and reads who has the activation and the keyboard focus from a queued action,
	/// which closes the dialog again.
	/// </summary>
	private static Snapshot Open(PreviousWindow previous, ModalOptions options, bool isModal, Action<Window>? whileOpen = null)
	{
		Snapshot? snapshot = null;
		Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

		_ = dispatcher.BeginInvoke(
			DispatcherPriority.ApplicationIdle,

			() =>
			{
				ModalWindow dialog = PresentationSource
					.CurrentSources.OfType<PresentationSource>()
					.Select(source => source.RootVisual)
					.OfType<ModalWindow>()
					.Single();

				whileOpen?.Invoke(dialog);

				IInputElement? focused = Keyboard.FocusedElement;

				snapshot = new Snapshot(
					IsPreviousActive: previous.Window.IsActive,
					IsPreviousEnabled: IsWindowEnabled(new WindowInteropHelper(previous.Window).Handle),
					IsDialogActive: dialog.IsActive,
					IsKeyboardFocusInDialog: dialog.IsKeyboardFocusWithin,
					IsKeyboardFocusInPrevious: ReferenceEquals(focused, previous.Box)
				);

				dialog.Close();
			}
		);

		var session = new ModalSession<int>(dismissedResult: 0);

		try
		{
			if (isModal)
			{
				_ = ModalPresenter.Show(previous.Window, new TextBox { Width = 120.0 }, session, caption: "Dialog", options);
			}
			else
			{
				_ = ModalPresenter.ShowAsync(previous.Window, new TextBox { Width = 120.0 }, session, caption: "Dialog", options);

				// The window of a dialog that is not modal opens in the call, and the queued action runs once the dispatcher is idle.
				dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
			}
		}
		catch (Win32Exception exception)
		{
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
		}

		return snapshot ?? throw new InvalidOperationException("The queued action did not run.");
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowEnabled(nint window);

	/// <summary>What a test reads from the open dialog.</summary>
	private sealed record Snapshot(bool IsPreviousActive, bool IsPreviousEnabled, bool IsDialogActive, bool IsKeyboardFocusInDialog, bool IsKeyboardFocusInPrevious);

	/// <summary>The window that was active before the dialog opens, with a box that has the keyboard focus.</summary>
	private sealed class PreviousWindow : IDisposable
	{
		public PreviousWindow()
		{
			Box = new TextBox();

			Window = new Window
			{
				Title = "Previous",
				Width = 400.0,
				Height = 300.0,
				Left = 120.0,
				Top = 120.0,
				Content = Box,
				ShowActivated = false,
				ShowInTaskbar = false,
				WindowStartupLocation = WindowStartupLocation.Manual,
			};

			try
			{
				Window.Show();
			}
			catch (Win32Exception exception)
			{
				Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			}

			TestWindowActivation.Activate(Window);

			Assert.IsTrue(Box.Focus());
			Assert.IsTrue(Box.IsKeyboardFocused);
		}

		public Window Window { get; }

		public TextBox Box { get; }

		public void Dispose() => Window.Close();
	}
}
