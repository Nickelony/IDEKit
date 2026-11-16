using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;

/// <summary>Groups the required and optional host hooks used by the <see cref="CodeLensController"/>.</summary>
/// <remarks>
/// The controller runs <see cref="GetText"/>, <see cref="GetVisibleRange"/>,
/// <see cref="ShowLenses"/> and <see cref="Detach"/>
/// on its dispatcher thread. A hook should not throw: a failure that escapes one of those is contained and logged,
/// while a failure of <see cref="TryRunAsync"/> reaches the caller of <see cref="CodeLensController.RunAsync"/>.
/// The controller rejects a <see cref="GetText"/>, <see cref="GetVisibleRange"/>,
/// <see cref="ShowLenses"/> or <see cref="TryRunAsync"/> that is <see langword="null"/>.
/// </remarks>
public sealed class CodeLensControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>
	/// Returns the range of the text that the editor shows, widened by whatever margin the host wants
	/// lenses resolved for, or <see langword="null"/> when the editor shows nothing.
	/// </summary>
	/// <remarks>
	/// The controller resolves only the lenses without text that start inside the range,
	/// and asks again after <see cref="CodeLensController.HandleViewportChanged"/>. A host without a viewport returns
	/// the whole text.
	/// </remarks>
	public required Func<TextRange?> GetVisibleRange { get; init; }

	/// <summary>Shows the lenses in the editor, for example as lines of text above the declarations.</summary>
	/// <remarks>
	/// The controller calls it with the lenses in the order of the answer, an empty list included,
	/// and again as the provider resolves a lens that it listed without text. The ranges address the text
	/// that <see cref="GetText"/> returned when the request started.
	/// </remarks>
	public required Action<IReadOnlyList<CodeLens>> ShowLenses { get; init; }

	/// <summary>Runs the command of a lens the user chose, and reports whether the host ran the command.</summary>
	/// <remarks>
	/// What running means is the host's: <see cref="ICodeActionCommandRunner"/> runs a command that the language
	/// server executes.
	/// </remarks>
	public required Func<CodeActionCommand, CancellationToken, Task<bool>> TryRunAsync { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="CodeLensController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
