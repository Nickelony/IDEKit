using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors;

/// <summary>Groups the required and optional host hooks used by the <see cref="DocumentColorController"/>.</summary>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes
/// one is contained and logged. The controller rejects a <see cref="GetText"/> or <see cref="ShowColors"/>
/// that is <see langword="null"/>.
/// </remarks>
public sealed class DocumentColorControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>Shows the colors of a new answer in the editor, which replaces the colors it shows.</summary>
	/// <remarks>
	/// The controller calls it with every color of the document, an empty list included, and the ranges address
	/// the text that <see cref="GetText"/> returned when the request started.
	/// </remarks>
	public required Action<IReadOnlyList<DocumentColor>> ShowColors { get; init; }

	/// <summary>
	/// The optional hook that writes a presentation into the document: it receives the edits of one presentation,
	/// which address the text of the request, and applies them as one step.
	/// </summary>
	/// <remarks>
	/// Without it, <see cref="DocumentColorController.TryApplyPresentation"/> applies nothing.
	/// </remarks>
	public Action<IReadOnlyList<TextIncrementalEdit>>? ApplyEdits { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="DocumentColorController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
