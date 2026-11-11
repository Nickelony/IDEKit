using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;

/// <summary>Groups the required and optional host hooks used by the <see cref="DocumentHighlightController"/>.</summary>
/// <param name="GetText">Returns the current text of the document, which a request sends to the provider.</param>
/// <param name="GetCaretOffset">Returns the current caret offset in the text that <paramref name="GetText"/> returns.</param>
/// <param name="ShowHighlights">
/// Shows the occurrences of a new answer in the editor, for example as background rectangles. The controller calls it with the occurrences
/// in the order of the answer, an empty list included, and the ranges address the text that <paramref name="GetText"/> returned
/// when the request started.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring, which the controller calls once, from <see cref="DocumentHighlightController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes one is contained and logged.
/// The controller rejects a <see cref="GetText"/>, <see cref="GetCaretOffset"/> or <see cref="ShowHighlights"/> that is <see langword="null"/>.
/// </remarks>
public readonly record struct DocumentHighlightControllerHooks(
	Func<string> GetText,
	Func<int> GetCaretOffset,
	Action<IReadOnlyList<DocumentHighlight>> ShowHighlights,
	Action? Detach = null
);
