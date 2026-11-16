using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;

/// <summary>Groups the required and optional host hooks used by the <see cref="SelectionRangeController"/>.</summary>
/// <remarks>
/// The controller runs every hook on the thread that calls it, which is the thread that owns the editor,
/// and rejects a required hook that is <see langword="null"/>.
/// </remarks>
public sealed class SelectionRangeControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>Returns the current selection as a span of the text, which is empty where the caret rests.</summary>
	public required Func<TextRange> GetSelection { get; init; }

	/// <summary>Selects a span of the text and leaves the caret at its end.</summary>
	public required Action<TextRange> SetSelection { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="SelectionRangeController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
