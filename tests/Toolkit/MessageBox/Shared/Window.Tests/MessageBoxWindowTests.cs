#if AVALONIAMESSAGEBOX
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Verifies the window of the message box from one source for both toolkits: the buttons of a preset set with their captions and keys,
/// the outcome of a click, and the outcome of a window that closes without a choice, which is how Escape and the close button answer.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowTests
{
	private enum SaveKind
	{
		None = 0,
		Save = 1,
		Discard = 2,
	}

	private static MessageBoxWindow Open(
		MessageBoxButtons buttons,
		MessageBoxDefaultButton defaultButton,
		out Task<MessageBoxOutcome> outcome,
		MessageBoxWindowOptions? options = null,
		MessageBoxIcon icon = MessageBoxIcon.Question
	)
	{
		options = (options ?? MessageBoxWindowOptions.Default) with { PlaysSound = false };

		MessageBoxWindow window = MessageBoxWindow.Create(message: "Save the changes?", caption: "Unsaved changes", icon, options);

		outcome = PresentAsync(window, MessageBoxButtonFactory.Create(buttons, defaultButton, options.Labels));

		return window;
	}

	private static Task<TOutcome> PresentAsync<TOutcome>(MessageBoxWindow window, IReadOnlyList<MessageBoxButton<TOutcome>> buttons)
		where TOutcome : struct
	{
#if AVALONIAMESSAGEBOX
		return window.PresentAsync(owner: null, buttons, isModal: false);
#else
		try
		{
			return window.PresentAsync(owner: null, buttons, isModal: false);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIAMESSAGEBOX
	}

	private static void Click(Button button)
	{
#if AVALONIAMESSAGEBOX
		button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
		button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
#endif // AVALONIAMESSAGEBOX
	}

	private static T Await<T>(Task<T> task)
	{
#if AVALONIAMESSAGEBOX
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIAMESSAGEBOX
		Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)), "The window did not answer.");

		return task.Result;
	}

	private static string CaptionOf(Button button) => (string)button.Content!;

	[TestMethod]
	public void Buttons_OfAPresetSet_ShowTheCaptionsOfTheSetAndTheKeysTheyAnswer()
	{
		MessageBoxWindow window = Open(MessageBoxButtons.YesNoCancel, MessageBoxDefaultButton.Button2, out _);

		try
		{
			Assert.AreSequenceEqual(["Yes", "No", "Cancel"], window.Buttons.Select(CaptionOf));
			Assert.AreSequenceEqual([false, true, false], window.Buttons.Select(button => button.IsDefault));
			Assert.AreSequenceEqual([false, false, true], window.Buttons.Select(button => button.IsCancel));
			Assert.AreEqual("Unsaved changes", window.Title);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	[DataRow(0, MessageBoxOutcome.Yes)]
	[DataRow(1, MessageBoxOutcome.No)]
	[DataRow(2, MessageBoxOutcome.Cancel)]
	public void Click_OnAButton_AnswersItsOutcomeAndClosesTheWindow(int position, MessageBoxOutcome expected)
	{
		MessageBoxWindow window = Open(MessageBoxButtons.YesNoCancel, MessageBoxDefaultButton.None, out Task<MessageBoxOutcome> outcome);

		Click(window.Buttons[position]);

		Assert.AreEqual(expected, Await(outcome));
	}

	[TestMethod]
	[DataRow(MessageBoxButtons.OK, MessageBoxOutcome.OK)]
	[DataRow(MessageBoxButtons.OKCancel, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.YesNoCancel, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.RetryCancel, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.CancelTryContinue, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.YesNo, MessageBoxOutcome.None)]
	[DataRow(MessageBoxButtons.AbortRetryIgnore, MessageBoxOutcome.None)]
	public void Close_WithoutAChoice_AnswersTheCancelButtonOfTheSet_OrNoneWhenTheSetHasNone(MessageBoxButtons set, MessageBoxOutcome expected)
	{
		MessageBoxWindow window = Open(set, MessageBoxDefaultButton.Button1, out Task<MessageBoxOutcome> outcome);

		window.Close();

		Assert.AreEqual(expected, Await(outcome));
	}

	[TestMethod]
	public void Labels_OfTheOptions_ReplaceTheCaptionsOfThePresetButtons()
	{
		var options = MessageBoxWindowOptions.Default with { Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein" } };

		MessageBoxWindow window = Open(buttons: MessageBoxButtons.YesNo, defaultButton: MessageBoxDefaultButton.None, outcome: out _, options);

		try
		{
			Assert.AreSequenceEqual(["_Ja", "_Nein"], window.Buttons.Select(CaptionOf));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void CustomButtons_AnswerTheOutcomeTypeOfTheHost_AndTheCancelRoleAnswersWhenTheWindowCloses()
	{
		MessageBoxButton<SaveKind>[] buttons =
		[
			new("Save", SaveKind.Save, MessageBoxButtonRoles.Default),
			new("Discard", SaveKind.Discard),
		];

		MessageBoxWindow clicked = MessageBoxWindow.Create(message: "Keep it?", caption: null, icon: MessageBoxIcon.None, options: MessageBoxWindowOptions.Default with { PlaysSound = false });
		Task<SaveKind> clickedOutcome = PresentAsync(clicked, buttons);

		Click(clicked.Buttons[1]);

		Assert.AreEqual(SaveKind.Discard, Await(clickedOutcome));

		MessageBoxWindow closed = MessageBoxWindow.Create(message: "Keep it?", caption: null, icon: MessageBoxIcon.None, options: MessageBoxWindowOptions.Default with { PlaysSound = false });
		Task<SaveKind> closedOutcome = PresentAsync(closed, buttons);

		closed.Close();

		Assert.AreEqual(SaveKind.None, Await(closedOutcome));
	}

	[TestMethod]
	public void CustomButtons_WithACancelRole_AnswerItsOutcomeWhenTheWindowCloses()
	{
		MessageBoxButton<SaveKind>[] buttons =
		[
			new("Save", SaveKind.Save, MessageBoxButtonRoles.Default),
			new("Discard", SaveKind.Discard, MessageBoxButtonRoles.Cancel),
		];

		MessageBoxWindow window = MessageBoxWindow.Create(message: "Keep it?", caption: null, icon: MessageBoxIcon.Warning, options: MessageBoxWindowOptions.Default with { PlaysSound = false });
		Task<SaveKind> outcome = PresentAsync(window, buttons);

		window.Close();

		Assert.AreEqual(SaveKind.Discard, Await(outcome));
	}

	[TestMethod]
	public void ChooseOwner_NeverTakesAMainWindowThatIsNotShown()
	{
		var main = new Window();

		Assert.IsNull(MessageBoxWindow.ChooseOwner([main], main));
		Assert.IsNull(MessageBoxWindow.ChooseOwner([], main));
		Assert.IsNull(MessageBoxWindow.ChooseOwner([], mainWindow: null));
	}

#if AVALONIAMESSAGEBOX
	[TestMethod]
	public void ChooseOwner_TakesTheMainWindowOnceItIsShown()
	{
		var main = new Window();

		main.Show();

		try
		{
			Assert.AreSame(main, MessageBoxWindow.ChooseOwner([], main));
		}
		finally
		{
			main.Close();
		}
	}
#endif // AVALONIAMESSAGEBOX

	[TestMethod]
	public void TheStatics_RejectANullMessageAndUndefinedValues()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxWindow.ShowAsync(owner: null, message: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxWindow.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, icon: MessageBoxIcon.None, buttons: null!, options: null));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxWindow.ShowAsync(null, "text", buttons: (MessageBoxButtons)99));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxWindow.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, icon: (MessageBoxIcon)99, buttons: [], options: null));
	}
}
