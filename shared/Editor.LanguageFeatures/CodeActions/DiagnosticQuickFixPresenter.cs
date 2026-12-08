using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIA
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>
/// Shows the quick fixes of a <see cref="DiagnosticQuickFixController"/> in a menu where a hover popup was, and hands
/// the hover the hooks that ask for them.
/// </summary>
/// <remarks>
/// <para>
/// The presenter owns a <see cref="CodeActionPresenter"/> over
/// <see cref="DiagnosticQuickFixController.Controller"/> and never adds its margin to the text area, because the menu
/// opens at the position of the popup and not at a line. A host passes <see cref="Hooks"/> to the hover presenter
/// as its quick-fix hooks, and the link of the popup then opens the code action menu that the light bulb opens, with
/// the quick fixes of the hovered diagnostic and not those of the caret.
/// </para>
/// <para>
/// The presenter must be created and used on the thread that owns the text area. It owns the menu and not the
/// controller, so a host disposes the presenter and then the controller when the editor is torn down.
/// </para>
/// </remarks>
public sealed class DiagnosticQuickFixPresenter : IDisposable
{
	private readonly CodeActionPresenter _menu;

	/// <param name="textArea">The text area the menu belongs to.</param>
	/// <param name="quickFixes">The controller that finds the quick fixes of a diagnostic.</param>
	/// <param name="presentation">
	/// The menu presentation options, or <see langword="null"/> for the default menu that replaces its items in place
	/// when the quick fixes of the diagnostic change.
	/// </param>
	/// <param name="menuHooks">
	/// The optional hooks that restyle the menu and its items and report how a chosen action ended, or
	/// <see langword="null"/> for the plain menu.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/> or <paramref name="quickFixes"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	public DiagnosticQuickFixPresenter(
		TextArea textArea,
		DiagnosticQuickFixController quickFixes,
		CodeActionPresentationOptions? presentation = null,
		CodeActionMenuHooks? menuHooks = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(quickFixes);

		presentation ??= new CodeActionPresentationOptions { MenuOptions = CodeActionMenuOptions.Default with { RefreshOpenMenu = true } };

		_menu = new CodeActionPresenter(textArea, quickFixes.Controller, presentation, menuHooks);

		Hooks = new HoverQuickFixHooks(
			HasQuickFixesAsync: quickFixes.RequestAsync,
			TryOpenQuickFixes: (_, anchor) => _menu.TryOpenMenu(anchor)
		);
	}

	/// <summary>The hooks that give the hover popup of a diagnostic its quick-fix row.</summary>
	/// <remarks>
	/// The first hook is <see cref="DiagnosticQuickFixController.RequestAsync"/>, and the second opens the menu of
	/// this presenter at the position of the popup, after the click on the link has ended.
	/// </remarks>
	public HoverQuickFixHooks Hooks { get; }

	/// <summary>Closes the menu and detaches from the controller; the controller and the text area stay as they are.</summary>
	public void Dispose() => _menu.Dispose();
}
