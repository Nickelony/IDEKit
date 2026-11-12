#if AVALONIAMESSAGEBOX
using Avalonia.Controls;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;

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

	[TestMethod]
	public void Buttons_OfAPresetSet_ShowTheCaptionsOfTheSetAndTheKeysTheyAnswer()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			options: MessageBoxWindowOptions.Default,
			buttons: MessageBoxButtons.YesNoCancel,
			outcome: out _,
			defaultButton: MessageBoxDefaultButton.Button2
		);

		try
		{
			Assert.AreSequenceEqual(["Yes", "No", "Cancel"], window.Buttons.Select(MessageBoxWindowTestHelpers.CaptionOf));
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
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default,
			MessageBoxButtons.YesNoCancel,
			out Task<MessageBoxOutcome> outcome
		);

		MessageBoxWindowTestHelpers.Click(window.Buttons[position]);

		Assert.AreEqual(expected, MessageBoxWindowTestHelpers.Await(outcome));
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
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			options: MessageBoxWindowOptions.Default,
			buttons: set,
			out Task<MessageBoxOutcome> outcome,
			defaultButton: MessageBoxDefaultButton.Button1
		);

		window.Close();

		Assert.AreEqual(expected, MessageBoxWindowTestHelpers.Await(outcome));
	}

	[TestMethod]
	public void Labels_OfTheOptions_ReplaceTheCaptionsOfThePresetButtons()
	{
		var labels = new MessageBoxLabels
		{
			OK = "a",
			Yes = "b",
			No = "c",
			Abort = "d",
			Retry = "e",
			Ignore = "f",
			Cancel = "g",
			TryAgain = "h",
			Continue = "i",
		};

		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { Labels = labels };

		(MessageBoxButtons Set, string[] Captions)[] sets =
		[
			(MessageBoxButtons.OK, ["a"]),
			(MessageBoxButtons.OKCancel, ["a", "g"]),
			(MessageBoxButtons.AbortRetryIgnore, ["d", "e", "f"]),
			(MessageBoxButtons.YesNoCancel, ["b", "c", "g"]),
			(MessageBoxButtons.YesNo, ["b", "c"]),
			(MessageBoxButtons.RetryCancel, ["e", "g"]),
			(MessageBoxButtons.CancelTryContinue, ["g", "h", "i"]),
		];

		foreach ((MessageBoxButtons set, string[] captions) in sets)
		{
			MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(options, set);

			try
			{
				Assert.AreSequenceEqual(captions, window.Buttons.Select(MessageBoxWindowTestHelpers.CaptionOf));
			}
			finally
			{
				window.Close();
			}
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

		MessageBoxWindowOptions options = MessageBoxWindowTestHelpers.Quiet(MessageBoxWindowOptions.Default);

		MessageBoxWindow clicked = MessageBoxWindowTestHelpers.Create(message: "Keep it?", caption: null, icon: MessageBoxIcon.None, options);
		Task<SaveKind> clickedOutcome = MessageBoxWindowTestHelpers.PresentAsync(clicked, buttons);

		MessageBoxWindowTestHelpers.Click(clicked.Buttons[1]);

		Assert.AreEqual(SaveKind.Discard, MessageBoxWindowTestHelpers.Await(clickedOutcome));

		MessageBoxWindow closed = MessageBoxWindowTestHelpers.Create(message: "Keep it?", caption: null, icon: MessageBoxIcon.None, options);
		Task<SaveKind> closedOutcome = MessageBoxWindowTestHelpers.PresentAsync(closed, buttons);

		closed.Close();

		Assert.AreEqual(SaveKind.None, MessageBoxWindowTestHelpers.Await(closedOutcome));
	}

	[TestMethod]
	public void CustomButtons_WithACancelRole_AnswerItsOutcomeWhenTheWindowCloses()
	{
		MessageBoxButton<SaveKind>[] buttons =
		[
			new("Save", SaveKind.Save, MessageBoxButtonRoles.Default),
			new("Discard", SaveKind.Discard, MessageBoxButtonRoles.Cancel),
		];

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Create(
			message: "Keep it?",
			caption: null,
			icon: MessageBoxIcon.Warning,
			options: MessageBoxWindowTestHelpers.Quiet(MessageBoxWindowOptions.Default)
		);

		Task<SaveKind> outcome = MessageBoxWindowTestHelpers.PresentAsync(window, buttons);

		window.Close();

		Assert.AreEqual(SaveKind.Discard, MessageBoxWindowTestHelpers.Await(outcome));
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

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			MessageBoxWindow.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, icon: MessageBoxIcon.None, buttons: null!, options: null)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			MessageBoxWindow.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, icon: MessageBoxIcon.None, buttons: null!)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxWindow.ShowAsync(null, "text", buttons: (MessageBoxButtons)99));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			MessageBoxWindow.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, icon: (MessageBoxIcon)99, buttons: [], options: null)
		);
	}
}
