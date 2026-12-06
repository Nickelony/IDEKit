using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

/// <summary>Groups the required and optional host hooks used by the <see cref="StickyScrollController"/>.</summary>
/// <param name="ShowHeaders">
/// Shows the pinned headers from the outermost to the innermost, including an empty list, for example as rows
/// over the top of the view. The controller calls it only when the headers differ from the ones it showed last.
/// </param>
/// <param name="ScrollToLineIndex">
/// Scrolls the view so that the zero-based line is its first visible line; the controller calls it for a picked header.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the host wiring,
/// which the controller calls once, from <see cref="StickyScrollController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller has no dispatcher: it runs a hook on the thread that constructs it, that calls
/// <see cref="StickyScrollController.HandleViewportChanged"/>, <see cref="StickyScrollController.Pick"/> or
/// <see cref="StickyScrollController.Dispose"/>, or that raises <see cref="DocumentSymbolController.Changed"/>, which is
/// the dispatcher thread when the symbol controller is used as documented. A hook should not throw: a failure that
/// escapes one is contained and logged. The controller rejects a <see cref="ShowHeaders"/> or <see cref="ScrollToLineIndex"/>
/// that is <see langword="null"/>.
/// </remarks>
public readonly record struct StickyScrollControllerHooks(
	Action<IReadOnlyList<StickyScrollHeader>> ShowHeaders,
	Action<int> ScrollToLineIndex,
	Action? Detach = null
);
