namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>Groups the required and optional host hooks used by the <see cref="FoldingController"/>.</summary>
/// <param name="GetText">
/// Returns the current text of the document, which a request sends to the provider and which the controller maps
/// the lines of an answer onto.
/// </param>
/// <param name="ShowFolds">
/// Shows the folds of a new answer in the editor, for example as the sections of a folding margin.
/// The controller calls it with the folds in start order, an empty list included, and the offsets address the text
/// that <paramref name="GetText"/> returned when the request started.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring,
/// which the controller calls once, from <see cref="FoldingController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes
/// one is contained and logged. The controller rejects a <see cref="GetText"/> or <see cref="ShowFolds"/>
/// that is <see langword="null"/>.
/// </remarks>
public readonly record struct FoldingControllerHooks(Func<string> GetText, Action<IReadOnlyList<FoldPlan>> ShowFolds, Action? Detach = null);
