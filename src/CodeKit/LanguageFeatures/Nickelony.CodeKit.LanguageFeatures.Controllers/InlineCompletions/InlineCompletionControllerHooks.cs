using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;

/// <summary>Groups the required and optional host hooks used by the <see cref="InlineCompletionController"/>.</summary>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes
/// one is contained and logged. The controller rejects a hook that is required and <see langword="null"/>.
/// </remarks>
public sealed class InlineCompletionControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>Returns the current caret offset in the text that <see cref="GetText"/> returns.</summary>
	public required Func<int> GetCaretOffset { get; init; }

	/// <summary>
	/// Shows the faded text of the current suggestion after the caret, or removes it when the argument
	/// is <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The controller calls it again whenever the text, the suggestion on offer or the part not yet typed changes.
	/// </remarks>
	public required Action<InlineCompletionGhost?> ShowGhost { get; init; }

	/// <summary>
	/// Replaces a range of the document with a text and puts the caret after the new text, as one undo step.
	/// </summary>
	/// <remarks>
	/// The controller calls it to accept a suggestion or a word of it, and the host reports the change it makes
	/// back through <see cref="InlineCompletionController.HandleTextChanged"/> like any other edit.
	/// </remarks>
	public required Action<TextRange, string> ReplaceText { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="InlineCompletionController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
