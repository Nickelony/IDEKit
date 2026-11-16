using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlayHints;

/// <summary>Groups the required and optional host hooks used by the <see cref="InlayHintController"/>.</summary>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw:
/// a failure that escapes one is contained and logged. The controller rejects a <see cref="GetText"/>,
/// <see cref="GetVisibleRange"/> or <see cref="ShowHints"/> that is <see langword="null"/>.
/// </remarks>
public sealed class InlayHintControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>
	/// Returns the range of the text that the editor shows, widened by whatever margin the host
	/// wants hints for, or <see langword="null"/> when the editor shows nothing.
	/// </summary>
	/// <remarks>
	/// The controller clips the range to the text it requests.
	/// </remarks>
	public required Func<TextRange?> GetVisibleRange { get; init; }

	/// <summary>Shows the hints of a new answer in the editor.</summary>
	/// <remarks>
	/// The controller calls it with the range it requested and the hints of that range, an empty list included,
	/// and the hints address the text that <see cref="GetText"/> returned when the request started. The host replaces
	/// the hints it shows inside the range, and keeps the ones outside it.
	/// </remarks>
	public required Action<TextRange, IReadOnlyList<InlayHint>> ShowHints { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="InlayHintController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
