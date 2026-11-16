namespace Nickelony.Toolkit.MessageBox;

/// <summary>
/// The answer of a text prompt: the outcome of the button that closed it and the text the person accepted.
/// </summary>
/// <param name="Outcome">
/// The outcome of the button the person chose: <see cref="MessageBoxOutcome.OK"/> to accept,
/// and <see cref="MessageBoxOutcome.Cancel"/> for the cancel button, Escape and the close button of the window.
/// </param>
/// <param name="Text">
/// The text of the field when <paramref name="Outcome"/> is <see cref="MessageBoxOutcome.OK"/>,
/// and otherwise <see langword="null"/>.
/// </param>
public readonly record struct MessageBoxPromptResult(MessageBoxOutcome Outcome, string? Text);
