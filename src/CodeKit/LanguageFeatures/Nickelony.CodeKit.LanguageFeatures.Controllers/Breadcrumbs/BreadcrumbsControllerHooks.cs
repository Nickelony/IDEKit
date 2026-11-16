using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;

/// <summary>Groups the required and optional host hooks used by the <see cref="BreadcrumbsController"/>.</summary>
/// <param name="ShowPath">
/// Shows the symbol path of the caret, for example as the segments of a bar. The controller calls it with the segments
/// from the outermost to the innermost, an empty list included, only when the path differs from the one it showed last.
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
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes
/// one is contained and logged. The controller rejects a <see cref="ShowPath"/> or <see cref="MoveCaretTo"/>
/// that is <see langword="null"/>.
/// </remarks>
public readonly record struct BreadcrumbsControllerHooks(
	Action<IReadOnlyList<DocumentSymbolPathSegment>> ShowPath,
	Action<TextRange> MoveCaretTo,
	Action? Detach = null
);
