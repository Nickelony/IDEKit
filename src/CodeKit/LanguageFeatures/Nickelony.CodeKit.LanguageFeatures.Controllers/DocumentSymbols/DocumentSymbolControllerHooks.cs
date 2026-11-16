namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>Groups the required and optional host hooks used by the <see cref="DocumentSymbolController"/>.</summary>
/// <param name="GetText">
/// Returns the current text of the document, which a request sends to the provider; the controller calls
/// it on its dispatcher thread.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring,
/// which the controller calls once, from <see cref="DocumentSymbolController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw: a failure that escapes
/// one is contained and logged. The controller rejects a <see cref="GetText"/> that is <see langword="null"/>.
/// </remarks>
public readonly record struct DocumentSymbolControllerHooks(Func<string> GetText, Action? Detach = null);
