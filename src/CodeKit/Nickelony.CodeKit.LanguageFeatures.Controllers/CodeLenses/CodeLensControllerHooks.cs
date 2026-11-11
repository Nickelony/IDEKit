using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;

/// <summary>Groups the required and optional host hooks used by the <see cref="CodeLensController"/>.</summary>
/// <param name="GetText">Returns the current text of the document, which a request sends to the provider.</param>
/// <param name="ShowLenses">
/// Shows the lenses in the editor, for example as lines of text above the declarations. The controller calls it with the lenses in the order
/// of the answer, an empty list included, and again as the provider resolves a lens that it listed without text. The ranges address the text
/// that <paramref name="GetText"/> returned when the request started.
/// </param>
/// <param name="TryRunAsync">
/// Runs the command of a lens the user chose, whatever that means to the host: <see cref="ICodeActionCommandRunner"/> runs a command
/// that the language server executes. It reports whether the host ran the command.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring, which the controller calls once, from <see cref="CodeLensController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs <paramref name="GetText"/>, <paramref name="ShowLenses"/> and <paramref name="Detach"/>
/// on its dispatcher thread. A hook should not throw: a failure that escapes one of those is contained and logged, while a failure
/// of <paramref name="TryRunAsync"/> reaches the caller of <see cref="CodeLensController.RunAsync"/>. The controller rejects a <see cref="GetText"/>,
/// <see cref="ShowLenses"/> or <see cref="TryRunAsync"/> that is <see langword="null"/>.
/// </remarks>
public readonly record struct CodeLensControllerHooks(
	Func<string> GetText,
	Action<IReadOnlyList<CodeLens>> ShowLenses,
	Func<CodeActionCommand, CancellationToken, Task<bool>> TryRunAsync,
	Action? Detach = null
);
