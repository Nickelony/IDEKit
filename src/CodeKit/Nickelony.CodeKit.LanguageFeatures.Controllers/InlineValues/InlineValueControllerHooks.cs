using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues;

/// <summary>Groups the required and optional host hooks used by the <see cref="InlineValueController"/>.</summary>
/// <param name="GetText">Returns the current text of the document, which a request sends to the provider.</param>
/// <param name="GetVisibleRange">
/// Returns the range of the text that the editor shows, widened by whatever margin the host
/// wants values for, or <see langword="null"/> when the editor shows nothing. The controller clips the range to the text it requests.
/// </param>
/// <param name="ShowValues">
/// Shows the values of a new answer in the editor. The controller calls it with the range it requested and the values of that range,
/// an empty list included, and the values address the text that <paramref name="GetText"/> returned when the request started. The host replaces
/// the values it shows inside the range, and keeps the ones outside it.
/// </param>
/// <param name="EvaluateAsync">
/// The optional hook that asks the debugger for the content of a variable or the result of an expression, which the controller calls for each value
/// of kind <see cref="InlineValueKind.VariableLookup"/> or <see cref="InlineValueKind.EvaluatableExpression"/>. It returns the text of the result,
/// or <see langword="null"/> when the debugger has none, which leaves the value out. Without the hook, the controller shows the values of kind
/// <see cref="InlineValueKind.Text"/> only.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring, which the controller calls once, from <see cref="InlineValueController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller starts every hook on its dispatcher thread. A hook should not throw: a failure that escapes one is contained and logged,
/// and a failed <paramref name="EvaluateAsync"/> leaves out only the value it was asked about. The controller rejects a <see cref="GetText"/>,
/// <see cref="GetVisibleRange"/> or <see cref="ShowValues"/> that is <see langword="null"/>.
/// </remarks>
public readonly record struct InlineValueControllerHooks(
	Func<string> GetText,
	Func<TextRange?> GetVisibleRange,
	Action<TextRange, IReadOnlyList<ResolvedInlineValue>> ShowValues,
	Func<InlineValue, CancellationToken, Task<string?>>? EvaluateAsync = null,
	Action? Detach = null
);
