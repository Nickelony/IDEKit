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
/// replace it.
/// </param>
/// <remarks>
/// <para>
/// The presenter owns the row and the host owns
/// the quick fixes, so a host that finds them through a <c>DiagnosticQuickFixController</c> passes <c>RequestAsync</c>
/// as the first hook and <c>TryOpenMenu(Point)</c> of the <c>CodeActionPresenter</c> over its controller as the second.
/// A hook that throws shows no row, and a diagnostic without quick fixes shows none either.
/// </para>
/// <para>
/// The row appears after the popup showed, so the hover never waits for the answer, and the popup grows by the height
/// of the row.
/// </para>
/// </remarks>
public readonly record struct HoverQuickFixHooks(
	Func<Diagnostic, CancellationToken, Task<bool>> HasQuickFixesAsync,
	Func<Diagnostic, Point, bool> TryOpenQuickFixes
);
