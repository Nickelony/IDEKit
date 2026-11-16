using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights;

/// <summary>
/// Groups the required and optional host hooks used by the <see cref="DocumentHighlightController"/>.
/// </summary>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw:
/// a failure that escapes one is contained and logged. The controller rejects a <see cref="GetText"/>,
/// <see cref="GetCaretOffset"/> or <see cref="ShowHighlights"/> that is <see langword="null"/>.
/// </remarks>
public sealed class DocumentHighlightControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>Returns the current caret offset in the text that <see cref="GetText"/> returns.</summary>
	public required Func<int> GetCaretOffset { get; init; }

	/// <summary>Shows the occurrences of a new answer in the editor, for example as background rectangles.</summary>
	/// <remarks>
	/// The controller calls it with the occurrences in the order of the answer, an empty list included, and the ranges
	/// address the text that <see cref="GetText"/> returned when the request started.
	/// </remarks>
	public required Action<IReadOnlyList<DocumentHighlight>> ShowHighlights { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="DocumentHighlightController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
