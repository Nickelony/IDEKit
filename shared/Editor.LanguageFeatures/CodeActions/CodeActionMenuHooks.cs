using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>
/// Groups the optional host hooks that restyle the menu of a <see cref="CodeActionPresenter"/> and hear how a chosen action
/// ended.
/// </summary>
/// <remarks>
/// The hooks carry toolkit values (<see cref="ContextMenu"/> and <see cref="MenuItem"/>), so they belong to the binding
/// and not to the neutral <see cref="CodeActionControllerHooks"/>. Both hooks run on the text area's thread:
/// <see cref="ConfigureMenu"/> while the menu opens, and <see cref="ConfigureMenuItem"/> for each item the presenter
/// creates, also when <see cref="CodeActionMenuOptions.RefreshOpenMenu"/> replaces the items of an open menu.
/// <see cref="ActionRun"/> runs on the same thread after a chosen action ended. Host hooks should not throw: an
/// exception from <see cref="ConfigureMenu"/> or <see cref="ConfigureMenuItem"/> escapes to the caller of the
/// presenter's open member.
/// </remarks>
public sealed class CodeActionMenuHooks
{
	/// <summary>The optional hook that configures the actions menu before it opens.</summary>
	/// <remarks>
	/// The presenter styles the menu by key and creates the menu items before invoking the hook, so the hook
	/// can override any value the style sets - for example the menu font - and style whatever the theme does not cover.
	/// An exception it throws propagates to the <see cref="CodeActionPresenter.TryOpenMenu()"/> caller before the menu
	/// is tracked or shown.
	/// </remarks>
	public Action<ContextMenu>? ConfigureMenu { get; init; }

	/// <summary>The optional hook that configures a created menu item before it shows, in a menu that opens or refreshes.</summary>
	/// <remarks>
	/// The presenter renders the action
	/// title as a text element, applies the preferred-action emphasis, and wires the item's click to the controller's
	/// apply-edit hook before invoking this hook. The hook can therefore restyle the item, for example with an icon
	/// or a different font weight, without changing what clicking it does. An exception it throws propagates
	/// to the <see cref="CodeActionPresenter.TryOpenMenu()"/> caller before the menu is tracked.
	/// </remarks>
	public Action<MenuItem, CodeAction>? ConfigureMenuItem { get; init; }

	/// <summary>The optional hook that reports how an action that the user chose in the menu ended.</summary>
	/// <remarks>
	/// <para>
	/// The menu calls the hook once for each chosen item, on the text area's thread after the run ended, with the
	/// action and the <see cref="CodeActionRunOutcome"/> of <see cref="CodeActionController.RunAsync"/>. A host
	/// shows why nothing changed, for example for <see cref="CodeActionRunOutcome.Stale"/> or
	/// <see cref="CodeActionRunOutcome.EditRefused"/>.
	/// </para>
	/// <para>
	/// A submenu runs nothing and reports nothing, and the hook is not called after the presenter was disposed. A
	/// menu that <see cref="CodeActionPresentationOptions.MenuFactory"/> supplies does not call it, because that
	/// menu receives the outcome from the task of its own run callback. The click that started the run has returned
	/// by then, so an exception that the hook throws faults a task that nothing awaits, and a hook should not throw.
	/// </para>
	/// </remarks>
	public Action<CodeAction, CodeActionRunOutcome>? ActionRun { get; init; }
}
