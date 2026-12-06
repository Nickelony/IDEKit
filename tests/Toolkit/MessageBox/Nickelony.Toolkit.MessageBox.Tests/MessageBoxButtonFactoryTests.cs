namespace Nickelony.Toolkit.MessageBox.Tests;

[TestClass]
public sealed class MessageBoxButtonFactoryTests
{
	private static string[] Describe(MessageBoxButtons buttons, MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None)
	{
		return
		[
			.. MessageBoxButtonFactory
				.Create(buttons, defaultButton)
				.Select(button =>
					$"{button.Content}:{button.Outcome}:{(button.Roles.HasFlag(ModalButtonRoles.Default) ? "D" : "")}{(button.Roles.HasFlag(ModalButtonRoles.Cancel) ? "C" : "")}"
				),
		];
	}

	[TestMethod]
	public void Create_EverySetShowsItsButtonsInTheOrderOfTheWindowsMessageBox()
	{
		Assert.AreSequenceEqual(["OK:OK:C"], Describe(MessageBoxButtons.OK));
		Assert.AreSequenceEqual(["OK:OK:", "Cancel:Cancel:C"], Describe(MessageBoxButtons.OKCancel));
		Assert.AreSequenceEqual(["Abort:Abort:", "Retry:Retry:", "Ignore:Ignore:"], Describe(MessageBoxButtons.AbortRetryIgnore));
		Assert.AreSequenceEqual(["Yes:Yes:", "No:No:", "Cancel:Cancel:C"], Describe(MessageBoxButtons.YesNoCancel));
		Assert.AreSequenceEqual(["Yes:Yes:", "No:No:"], Describe(MessageBoxButtons.YesNo));
		Assert.AreSequenceEqual(["Retry:Retry:", "Cancel:Cancel:C"], Describe(MessageBoxButtons.RetryCancel));
		Assert.AreSequenceEqual(["Cancel:Cancel:C", "Try Again:TryAgain:", "Continue:Continue:"], Describe(MessageBoxButtons.CancelTryContinue));
	}

	[TestMethod]
	[DataRow(MessageBoxDefaultButton.Button1, 0)]
	[DataRow(MessageBoxDefaultButton.Button2, 1)]
	[DataRow(MessageBoxDefaultButton.Button3, 2)]
	public void Create_TheDefaultButtonIsTheOneAtItsPosition(MessageBoxDefaultButton defaultButton, int position)
	{
		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(MessageBoxButtons.YesNoCancel, defaultButton);

		for (int index = 0; index < buttons.Count; index++)
			Assert.AreEqual(index == position, buttons[index].Roles.HasFlag(ModalButtonRoles.Default), $"button {index}");
	}

	[TestMethod]
	public void Create_WithoutADefaultButton_GivesTheFirstButtonTheDefaultRole()
	{
		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(MessageBoxButtons.YesNoCancel);

		Assert.IsTrue(buttons[0].Roles.HasFlag(ModalButtonRoles.Default));
		Assert.AreEqual(1, buttons.Count(button => button.Roles.HasFlag(ModalButtonRoles.Default)));
	}

	[TestMethod]
	public void Create_ExplicitlyNoDefaultButton_GivesNoButtonTheDefaultRole()
	{
		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(
			MessageBoxButtons.YesNoCancel,
			MessageBoxDefaultButton.None
		);

		Assert.IsFalse(buttons.Any(button => button.Roles.HasFlag(ModalButtonRoles.Default)));
	}

	[TestMethod]
	public void Create_ADefaultButtonTheSetLacks_GivesNoButtonTheDefaultRole()
	{
		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(
			MessageBoxButtons.OK,
			MessageBoxDefaultButton.Button3
		);

		Assert.IsFalse(buttons.Any(button => button.Roles.HasFlag(ModalButtonRoles.Default)));
	}

	[TestMethod]
	public void Create_TheOnlyOKButtonIsBothTheDefaultAndTheCancelButton()
	{
		MessageBoxButton<MessageBoxOutcome> button = MessageBoxButtonFactory.Create(MessageBoxButtons.OK, MessageBoxDefaultButton.Button1).Single();
		Assert.AreEqual(ModalButtonRoles.Default | ModalButtonRoles.Cancel, button.Roles);
	}

	[TestMethod]
	[DataRow(MessageBoxButtons.OK, MessageBoxOutcome.OK)]
	[DataRow(MessageBoxButtons.OKCancel, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.YesNoCancel, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.RetryCancel, MessageBoxOutcome.Cancel)]
	[DataRow(MessageBoxButtons.CancelTryContinue, MessageBoxOutcome.Cancel)]
	public void Create_EscapeAndTheCloseButtonAnswerTheCancelButtonOfTheSet(MessageBoxButtons set, MessageBoxOutcome expected)
	{
		MessageBoxButton<MessageBoxOutcome> cancel = MessageBoxButtonFactory
			.Create(set)
			.Single(button => button.Roles.HasFlag(ModalButtonRoles.Cancel));

		Assert.AreEqual(expected, cancel.Outcome);
	}

	[TestMethod]
	[DataRow(MessageBoxButtons.YesNo)]
	[DataRow(MessageBoxButtons.AbortRetryIgnore)]
	public void Create_ASetWithoutACancelButton_GivesNoButtonTheCancelRole(MessageBoxButtons set) =>
		Assert.IsFalse(MessageBoxButtonFactory.Create(set).Any(button => button.Roles.HasFlag(ModalButtonRoles.Cancel)));

	[TestMethod]
	public void Create_TheLabelsReplaceTheTextsOfTheButtons()
	{
		MessageBoxLabels labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein", Cancel = "Abbrechen" };

		Assert.AreSequenceEqual(
			["_Ja", "_Nein", "Abbrechen"],
			MessageBoxButtonFactory.Create(MessageBoxButtons.YesNoCancel, labels: labels).Select(button => (string)button.Content)
		);
	}

	[TestMethod]
	public void Create_AnUndefinedSetOrDefaultButton_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxButtonFactory.Create((MessageBoxButtons)99));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxButtonFactory.Create(MessageBoxButtons.OK, (MessageBoxDefaultButton)99));
	}

	[TestMethod]
	public void Labels_ANullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxLabels.Default with { OK = null! });

	[TestMethod]
	public void Labels_ANullClearText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxLabels.Default with { Clear = null! });

	[TestMethod]
	public void Labels_DefaultIsEnglish()
	{
		Assert.AreEqual("OK", MessageBoxLabels.Default.OK);
		Assert.AreEqual("Yes", MessageBoxLabels.Default.Yes);
		Assert.AreEqual("No", MessageBoxLabels.Default.No);
		Assert.AreEqual("Clear", MessageBoxLabels.Default.Clear);
		Assert.AreEqual("Abort", MessageBoxLabels.Default.Abort);
		Assert.AreEqual("Retry", MessageBoxLabels.Default.Retry);
		Assert.AreEqual("Ignore", MessageBoxLabels.Default.Ignore);
		Assert.AreEqual("Cancel", MessageBoxLabels.Default.Cancel);
		Assert.AreEqual("Try Again", MessageBoxLabels.Default.TryAgain);
		Assert.AreEqual("Continue", MessageBoxLabels.Default.Continue);
	}

	[TestMethod]
	public void Create_GivesNoPresetButtonAStyleKey()
	{
		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(
			MessageBoxButtons.YesNoCancel,
			MessageBoxDefaultButton.Button2
		);

		Assert.IsTrue(buttons.All(button => button.StyleKey is null));
	}

	[TestMethod]
	public void Button_CarriesTheContentTheOutcomeTheRolesAndTheStyleKey()
	{
		var button = new MessageBoxButton<MessageBoxOutcome>(
			Content: "Save",
			Outcome: MessageBoxOutcome.Yes,
			Roles: ModalButtonRoles.Default,
			StyleKey: "accent"
		);

		Assert.AreEqual("Save", button.Content);
		Assert.AreEqual(MessageBoxOutcome.Yes, button.Outcome);
		Assert.AreEqual(ModalButtonRoles.Default, button.Roles);
		Assert.AreEqual("accent", button.StyleKey);
	}
}
