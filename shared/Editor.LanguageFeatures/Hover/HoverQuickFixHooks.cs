using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
#if AVALONIAEDIT
using Avalonia;
#else
using System.Windows;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif

/// <summary>Groups the host hooks that give the hover of a diagnostic a row that opens its quick fixes.</summary>
/// <param name="HasQuickFixesAsync">
/// Asks whether a diagnostic has quick fixes, after the popup showed it, and completes with <see langword="true"/> when it has, which adds the row.
/// The token is canceled when the popup shows another content or closes, so the answer of a superseded request is never used.
/// </param>
/// <param name="OpenQuickFixes">
/// Opens the quick fixes of a diagnostic at a position in the coordinate space of the text area,
/// which is where the popup was, and returns whether they opened. The popup closes before the call, so the quick fixes replace the popup.
/// </param>
/// <remarks>
/// <para>
/// The presenter owns the row and the host owns the quick fixes, so a host that finds them through a <c>DiagnosticQuickFixController</c>
/// passes <c>RequestAsync</c> as the first hook and <c>TryOpenMenu(Point)</c> of the <c>CodeActionPresenter</c> over its controller as the second.
/// A hook that throws shows no row, and a diagnostic without quick fixes shows none either.
/// </para>
/// <para>
/// The row appears after the popup showed, so the hover never waits for the answer, and the popup grows by the height of the row.
/// </para>
/// </remarks>
public readonly record struct HoverQuickFixHooks(
	Func<Diagnostic, CancellationToken, Task<bool>> HasQuickFixesAsync,
	Func<Diagnostic, Point, bool> OpenQuickFixes
);
