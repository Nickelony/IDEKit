#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the window of the message box from one source for both toolkits: the buttons of a preset
/// set with their captions and keys, the outcome of a click, and the outcome of a window that closes without a choice,
/// which is how Escape and the close button answer.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresenterTests
{
	public required TestContext TestContext { get; set; }

	private enum SaveKind
	{
		None = 0,
		Save = 1,
		Discard = 2,
	}

	[TestMethod]
	public void Buttons_OfAPresetSet_ShowTheCaptionsOfTheSetAndTheKeysTheyAnswer()
	{
		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			options: MessageBoxPresentationOptions.Default,
			buttons: MessageBoxButtons.YesNoCancel,
			outcome: out _,
			defaultButton: MessageBoxDefaultButton.Button2
		);

		try
		{
			Assert.AreSequenceEqual(["Yes", "No", "Cancel"], window.Buttons.Select(MessageBoxPresenterTestHelpers.CaptionOf));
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
		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			MessageBoxButtons.YesNoCancel,
			out Task<MessageBoxOutcome> outcome
		);

		MessageBoxPresenterTestHelpers.Click(window.Buttons[position]);

		Assert.AreEqual(expected, MessageBoxPresenterTestHelpers.Await(outcome));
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
		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			options: MessageBoxPresentationOptions.Default,
			buttons: set,
			out Task<MessageBoxOutcome> outcome,
			defaultButton: MessageBoxDefaultButton.Button1
		);

		window.Close();

		Assert.AreEqual(expected, MessageBoxPresenterTestHelpers.Await(outcome));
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

		MessageBoxPresentationOptions options = MessageBoxPresentationOptions.Default with { Labels = labels };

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
			MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(options, set);

			try
			{
				Assert.AreSequenceEqual(captions, window.Buttons.Select(MessageBoxPresenterTestHelpers.CaptionOf));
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
		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Default), new("Discard", SaveKind.Discard)];

		MessageBoxTestHost clicked = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> clickedOutcome,
			caption: null,
			icon: MessageBoxIcon.None,
			message: "Keep it?"
		);

		MessageBoxPresenterTestHelpers.Click(clicked.Buttons[1]);

		Assert.AreEqual(SaveKind.Discard, MessageBoxPresenterTestHelpers.Await(clickedOutcome));

		MessageBoxTestHost closed = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> closedOutcome,
			caption: null,
			icon: MessageBoxIcon.None,
			message: "Keep it?"
		);

		closed.Close();

		Assert.AreEqual(SaveKind.None, MessageBoxPresenterTestHelpers.Await(closedOutcome));
	}

	[TestMethod]
	public void CustomButtons_WithACancelRole_AnswerItsOutcomeWhenTheWindowCloses()
	{
		MessageBoxButton<SaveKind>[] buttons =
		[
			new("Save", SaveKind.Save, ModalButtonRoles.Default),
			new("Discard", SaveKind.Discard, ModalButtonRoles.Cancel),
		];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> outcome,
			caption: null,
			icon: MessageBoxIcon.Warning,
			message: "Keep it?"
		);

		window.Close();

		Assert.AreEqual(SaveKind.Discard, MessageBoxPresenterTestHelpers.Await(outcome));
	}

	[TestMethod]
	public void TheStatics_RejectANullMessageAndUndefinedValues()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxPresenter.ShowAsync(owner: null, message: null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			MessageBoxPresenter.ShowAsync<SaveKind>(
				owner: null,
				message: "text",
				caption: null,
				buttons: null!,
				icon: MessageBoxIcon.None,
				options: null
			)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxPresenter.ShowAsync(null, "text", buttons: (MessageBoxButtons)99));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			MessageBoxPresenter.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, buttons: [], icon: (MessageBoxIcon)99, options: null)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			MessageBoxPresenter.ShowAsync<SaveKind>(owner: null, message: "text", caption: null, buttons: [], icon: MessageBoxIcon.None, options: null)
		);
	}

	[TestMethod]
	public void ShowAsync_WithoutADefaultButton_GivesEnterToTheFirstButton_AndNoneLeavesEnterWithoutAnAnswer()
	{
		MessageBoxPresentationOptions quiet = MessageBoxPresenterTestHelpers.Quiet(MessageBoxPresentationOptions.Default);

		(bool[] byDefault, _) = MessageBoxPresenterTestHelpers.ShowAndRead(
			owner => MessageBoxPresenter.ShowAsync(owner, "Text", buttons: MessageBoxButtons.YesNoCancel, options: quiet),
			box => box.Buttons.Select(button => button.IsDefault).ToArray()
		);

		(bool[] byNone, _) = MessageBoxPresenterTestHelpers.ShowAndRead(
			owner =>
				MessageBoxPresenter.ShowAsync(
					owner,
					"Text",
					buttons: MessageBoxButtons.YesNoCancel,
					defaultButton: MessageBoxDefaultButton.None,
					options: quiet
				),

			box => box.Buttons.Select(button => button.IsDefault).ToArray()
		);

		Assert.AreSequenceEqual([true, false, false], byDefault);
		Assert.AreSequenceEqual([false, false, false], byNone);
	}

	[TestMethod]
	public void TheToken_CanceledWhileTheBoxIsOpen_ClosesTheBox_AndTheTaskThrows()
	{
		using var cancellation = new CancellationTokenSource();

		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Cancel)];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> outcome,
			cancellationToken: cancellation.Token
		);

		try
		{
			Assert.IsTrue(window.Window.IsVisible);

			cancellation.Cancel();

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(outcome));
			Assert.IsFalse(window.Window.IsVisible, "The token closes the box.");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheToken_CanceledOnAnotherThread_ClosesTheBox_AndTheTaskThrows()
	{
		using var cancellation = new CancellationTokenSource();

		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Cancel)];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> outcome,
			cancellationToken: cancellation.Token
		);

		try
		{
			Task.Run(cancellation.Cancel, TestContext.CancellationToken).GetAwaiter().GetResult();

			MessageBoxPresenterTestHelpers.PumpUntilCompleted(outcome);

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(outcome));
			Assert.IsFalse(window.Window.IsVisible, "The token closes the box.");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheToken_CanceledByATimerWhileTheBoxIsOpen_ClosesTheBox_AndTheTaskThrows()
	{
		using var cancellation = new CancellationTokenSource();

		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Cancel)];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> outcome,
			cancellationToken: cancellation.Token
		);

		try
		{
			cancellation.CancelAfter(TimeSpan.FromMilliseconds(50.0));

			MessageBoxPresenterTestHelpers.PumpUntilCompleted(outcome);

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(outcome));
			Assert.IsFalse(window.Window.IsVisible, "The token closes the box.");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheToken_CanceledAfterTheUserClosedTheBox_KeepsTheAnswerOfTheClose()
	{
		using var cancellation = new CancellationTokenSource();

		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save), new("Discard", SaveKind.Discard, ModalButtonRoles.Cancel)];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> outcome,
			cancellationToken: cancellation.Token
		);

		window.Close();

		cancellation.Cancel();

		Assert.AreEqual(SaveKind.Discard, MessageBoxPresenterTestHelpers.Await(outcome));
	}

	[TestMethod]
	public void ThePromptToken_CanceledWhileThePromptIsOpen_ClosesIt_AndTheTaskThrows()
	{
		using var cancellation = new CancellationTokenSource();

		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = MessageBoxPresenterTestHelpers.PresentPromptAsync(
				owner,
				MessageBoxPresentationOptions.Default,
				MessageBoxPromptOptions.Default,
				out MessageBoxContent content,
				cancellation.Token
			);

			Assert.IsNotNull(content.InputPart);

			cancellation.Cancel();

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheToken_CanceledAfterTheUserAnswered_KeepsTheAnswer()
	{
		using var cancellation = new CancellationTokenSource();

		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save), new("Discard", SaveKind.Discard, ModalButtonRoles.Cancel)];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default,
			buttons,
			out Task<SaveKind> outcome,
			cancellationToken: cancellation.Token
		);

		MessageBoxPresenterTestHelpers.Click(window.Buttons[0]);

		cancellation.Cancel();

		Assert.AreEqual(SaveKind.Save, MessageBoxPresenterTestHelpers.Await(outcome));
	}

	[TestMethod]
	public void TheToken_CanceledBeforeTheCall_ReturnsACanceledTask_AndShowsNothing()
	{
		using var cancellation = new CancellationTokenSource();

		cancellation.Cancel();

		Task<MessageBoxOutcome> preset = MessageBoxPresenter.ShowAsync(owner: null, "Text", cancellationToken: cancellation.Token);

		Task<SaveKind> generic = MessageBoxPresenter.ShowAsync<SaveKind>(
			owner: null,
			"Text",
			caption: null,
			buttons: [new("Save", SaveKind.Save)],
			icon: MessageBoxIcon.None,
			options: null,
			input: null,
			cancellationToken: cancellation.Token
		);

		Task<MessageBoxPromptResult> prompt = MessageBoxPresenter.PromptAsync(owner: null, "Text", cancellationToken: cancellation.Token);

		Assert.IsTrue(preset.IsCanceled);
		Assert.IsTrue(generic.IsCanceled);
		Assert.IsTrue(prompt.IsCanceled);
	}
}
