namespace Nickelony.Toolkit.MessageBox;

/// <summary>Creates the buttons of a preset set, with the keys each one answers.</summary>
public static class MessageBoxButtonFactory
{
	/// <summary>Creates the buttons of a preset set in the order a message box shows them.</summary>
	/// <param name="buttons">The preset set.</param>
	/// <param name="defaultButton">Which button answers Enter.</param>
	/// <param name="labels">The texts of the buttons, or <see langword="null"/> for <see cref="MessageBoxLabels.Default"/>.</param>
	/// <param name="defaultButtonStyleKey">
	/// The style key of the button that answers Enter, or <see langword="null"/> for the look of the other buttons.
	/// </param>
	/// <returns>The buttons, left to right.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="buttons"/> or <paramref name="defaultButton"/> is not a defined value.
	/// </exception>
	/// <remarks>
	/// A set with a Cancel button gives it the cancel role, and the set of a single OK button gives that button the cancel role,
	/// as the Windows message box does, so Escape and the close button answer <see cref="MessageBoxOutcome.OK"/> there. Yes/No and Abort/Retry/Ignore
	/// have no cancel button, so closing the window answers <see cref="MessageBoxOutcome.None"/>. A default button the set does not have gives
	/// no button the default role.
	/// </remarks>
	public static IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> Create(
		MessageBoxButtons buttons,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxLabels? labels = null,
		string? defaultButtonStyleKey = null
	)
	{
		if (!Enum.IsDefined(buttons))
			throw new ArgumentOutOfRangeException(nameof(buttons));

		if (!Enum.IsDefined(defaultButton))
			throw new ArgumentOutOfRangeException(nameof(defaultButton));

		labels ??= MessageBoxLabels.Default;

		(string Text, MessageBoxOutcome Outcome)[] entries = buttons switch
		{
			MessageBoxButtons.OK => [(labels.OK, MessageBoxOutcome.OK)],
			MessageBoxButtons.OKCancel => [(labels.OK, MessageBoxOutcome.OK), (labels.Cancel, MessageBoxOutcome.Cancel)],

			MessageBoxButtons.AbortRetryIgnore =>
			[
				(labels.Abort, MessageBoxOutcome.Abort),
				(labels.Retry, MessageBoxOutcome.Retry),
				(labels.Ignore, MessageBoxOutcome.Ignore),
			],

			MessageBoxButtons.YesNoCancel =>
			[
				(labels.Yes, MessageBoxOutcome.Yes),
				(labels.No, MessageBoxOutcome.No),
				(labels.Cancel, MessageBoxOutcome.Cancel),
			],

			MessageBoxButtons.YesNo => [(labels.Yes, MessageBoxOutcome.Yes), (labels.No, MessageBoxOutcome.No)],
			MessageBoxButtons.RetryCancel => [(labels.Retry, MessageBoxOutcome.Retry), (labels.Cancel, MessageBoxOutcome.Cancel)],

			_ =>
			[
				(labels.Cancel, MessageBoxOutcome.Cancel),
				(labels.TryAgain, MessageBoxOutcome.TryAgain),
				(labels.Continue, MessageBoxOutcome.Continue),
			],
		};

		var created = new MessageBoxButton<MessageBoxOutcome>[entries.Length];

		for (int index = 0; index < entries.Length; index++)
		{
			(string text, MessageBoxOutcome outcome) = entries[index];

			bool isDefault = index == (int)defaultButton;
			MessageBoxButtonRoles roles = isDefault ? MessageBoxButtonRoles.Default : MessageBoxButtonRoles.None;

			if (outcome == MessageBoxOutcome.Cancel || buttons == MessageBoxButtons.OK)
				roles |= MessageBoxButtonRoles.Cancel;

			created[index] = new MessageBoxButton<MessageBoxOutcome>(
				Content: text,
				outcome,
				roles,
				StyleKey: isDefault ? defaultButtonStyleKey : null
			);
		}

		return created;
	}
}
