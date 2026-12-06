using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>Groups the optional host hooks that restyle the menu of a <see cref="CodeActionPresenter"/>.</summary>
/// <remarks>
/// The hooks carry toolkit values (<see cref="ContextMenu"/> and <see cref="MenuItem"/>), so they belong to the binding
/// and not to the neutral <see cref="CodeActionControllerHooks"/>. Both hooks run on the text area's thread:
/// <see cref="ConfigureMenu"/> while the menu opens, and <see cref="ConfigureMenuItem"/> for each item the presenter
/// creates, also when <see cref="CodeActionMenuOptions.RefreshOpenMenu"/> replaces the items of an open menu.
/// Host hooks should not throw: an exception escapes to the caller of the presenter's open member.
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
}
