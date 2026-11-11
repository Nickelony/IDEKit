using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions;

/// <summary>Groups the required and optional host hooks used by the <see cref="InlineCompletionController"/>.</summary>
/// <param name="GetText">Returns the current text of the document, which a request sends to the provider.</param>
/// <param name="GetCaretOffset">Returns the current caret offset in the text that <paramref name="GetText"/> returns.</param>
/// <param name="ShowGhost">
/// Shows the faded text of the current suggestion after the caret, or removes it when the argument is <see langword="null"/>. The controller calls
/// it again whenever the text, the suggestion on offer or the part not yet typed changes.
/// </param>
/// <param name="ReplaceText">
/// Replaces a range of the document with a text and puts the caret after the new text, as one undo step. The controller calls it to accept
/// a suggestion or a word of it, and the host reports the change it makes back through <see cref="InlineCompletionController.HandleTextChanged"/>
/// like any other edit.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring, which the controller calls once, from <see cref="InlineCompletionController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes one is contained and logged.
/// The controller rejects a hook that is required and <see langword="null"/>.
/// </remarks>
public readonly record struct InlineCompletionControllerHooks(
	Func<string> GetText,
	Func<int> GetCaretOffset,
	Action<InlineCompletionGhost?> ShowGhost,
	Action<TextRange, string> ReplaceText,
	Action? Detach = null
);
