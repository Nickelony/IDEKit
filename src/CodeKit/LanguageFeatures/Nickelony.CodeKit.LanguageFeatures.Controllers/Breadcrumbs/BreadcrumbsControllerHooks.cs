using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;

/// <summary>Groups the required and optional host hooks used by the <see cref="BreadcrumbsController"/>.</summary>
/// <param name="ShowSegments">
/// Shows the symbol path of the caret, such as a bar of segments. The controller calls it with the segments
/// from the outermost to the innermost, an empty list included, only when the path differs from the one shown last.
/// </param>
/// <param name="MoveCaretTo">
/// Moves the caret to a picked symbol and reveals it. The range is the name of the symbol, or the symbol
/// when the provider gave no name range, and its offsets address the text of the symbols that were shown.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the host wiring,
/// which the controller calls once, from <see cref="BreadcrumbsController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller has no dispatcher: it runs a hook on the thread that constructs it, that calls
/// <see cref="BreadcrumbsController.HandleCaretMoved"/>, <see cref="BreadcrumbsController.Pick"/> or
/// <see cref="BreadcrumbsController.Dispose"/>, or that raises <see cref="DocumentSymbolController.Changed"/>, which is
/// the dispatcher thread when the symbol controller is used as documented. A hook should not throw: a failure that
/// escapes one is contained and logged. The controller rejects a <see cref="ShowSegments"/> or <see cref="MoveCaretTo"/>
/// that is <see langword="null"/>.
/// </remarks>
public readonly record struct BreadcrumbsControllerHooks(
	Action<IReadOnlyList<DocumentSymbolPathSegment>> ShowSegments,
	Action<TextRange> MoveCaretTo,
	Action? Detach = null
);
