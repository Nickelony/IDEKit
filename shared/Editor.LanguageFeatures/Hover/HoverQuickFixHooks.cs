using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
#if AVALONIA
using Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else
using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif // AVALONIA

/// <summary>Groups the host hooks that give the hover of a diagnostic a row that opens its quick fixes.</summary>
/// <param name="HasQuickFixesAsync">
/// Asks whether a diagnostic has quick fixes after the popup showed it, and completes with <see langword="true"/>
/// when it has, adding the row. The token is canceled when the popup changes content or closes, so a superseded answer
/// is never used, and a hook ends with an <see cref="OperationCanceledException"/> when it observes that token, as
/// <c>DiagnosticQuickFixController.RequestAsync</c> does.
/// </param>
/// <param name="TryOpenQuickFixes">
/// Opens the quick fixes of a diagnostic at a position in the coordinate space of the text area,
/// where the popup was, and returns whether they opened. The popup closes before the call, so the quick fixes
/// replace it, and the call comes after the input that activated the row has ended, so the menu opens when the
/// popup no longer holds the pointer. The presenter does not act on the answer, which exists so that a method such as
/// <c>TryOpenMenu(Point)</c> binds to the hook.
/// </param>
/// <remarks>
/// <para>
/// The presenter owns the row and the host owns
/// the quick fixes, so a host that finds them through a <c>DiagnosticQuickFixController</c> takes the pair from
/// <c>DiagnosticQuickFixPresenter</c>, which builds it over a menu of its own. A host that wires the hooks itself passes
/// <c>RequestAsync</c> as the first hook and <c>TryOpenMenu(Point)</c> of a <c>CodeActionPresenter</c> over the controller
/// as the second. A diagnostic without quick fixes shows no row. The row opens the code action menu that the light bulb
/// opens, with the quick fixes of the diagnostic.
/// </para>
/// <para>
/// The presenter contains and logs a fault of either hook through its logger as a warning. A <c>HasQuickFixesAsync</c>
/// that throws or faults shows no row, and the popup stays as it is. A <c>TryOpenQuickFixes</c> that throws opens nothing,
/// because the popup closed before the call, and the fault does not reach the caller of the row.
/// </para>
/// <para>
/// The row appears after the popup showed, so the hover never waits for the answer, and the popup grows by the height
/// of the row.
/// </para>
/// <para>
/// The presenter calls both hooks on the text area's thread.
/// </para>
/// </remarks>
public readonly record struct HoverQuickFixHooks(
	Func<Diagnostic, CancellationToken, Task<bool>> HasQuickFixesAsync,
	Func<Diagnostic, Point, bool> TryOpenQuickFixes
);
