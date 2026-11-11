using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;

/// <summary>Groups the required and optional host hooks used by the <see cref="DocumentColorController"/>.</summary>
/// <param name="GetText">Returns the current text of the document, which a request sends to the provider.</param>
/// <param name="ShowColors">
/// Shows the colors of a new answer in the editor. The controller calls it with every color of the document, an empty list included, and the ranges
/// address the text that <paramref name="GetText"/> returned when the request started. The host replaces the colors it shows.
/// </param>
/// <param name="ApplyEdits">
/// The optional hook that writes a presentation into the document: it receives the edits of one presentation, which address the text of the request,
/// and applies them as one step. Without it, <see cref="DocumentColorController.TryApplyPresentation"/> applies nothing.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring, which the controller calls once, from <see cref="DocumentColorController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes one is contained and logged.
/// The controller rejects a <see cref="GetText"/> or <see cref="ShowColors"/> that is <see langword="null"/>.
/// </remarks>
public readonly record struct DocumentColorControllerHooks(
	Func<string> GetText,
	Action<IReadOnlyList<DocumentColor>> ShowColors,
	Action<IReadOnlyList<TextIncrementalEdit>>? ApplyEdits = null,
	Action? Detach = null
);
