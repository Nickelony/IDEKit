using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIA
using Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>Presents a list of code actions on a surface of the host, such as a popup or a command palette.</summary>
/// <remarks>
/// <para>
/// A <see cref="CodeActionPresenter"/> drives the menu from the text area's thread and disposes
/// it with the presenter. It calls <see cref="TryOpen"/> for each open gesture, and when the controller replaces
/// the action set it calls <see cref="TryRefresh"/> or <see cref="Close"/>, so the menu never shows stale items.
/// Read <see cref="IsOpen"/> instead of waiting for an event, because the menu closes itself when the user
/// dismisses it.
/// </para>
/// <para>
/// The default menu is a themed context menu that restores the focus of the editor when it closes;
/// a replacement does that itself.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a replacement keeps compiling.
/// </para>
/// </remarks>
public interface ICodeActionMenu : IDisposable
{
	/// <summary>Whether the menu is showing its actions.</summary>
	bool IsOpen { get; }

	/// <summary>Shows the actions, replacing a menu that is open.</summary>
	/// <param name="actions">
	/// The actions to present, in order; an action with children is a submenu that shows them.
	/// </param>
	/// <param name="anchor">The top-left position of the menu in the coordinate space of the text area.</param>
	/// <param name="runAsync">
	/// The callback that runs the action the user chose, which is never one with children. It may be called
	/// from any thread, because the presenter runs the action on the text area's thread.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the menu is showing the actions; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The task that <paramref name="runAsync"/> returns ends with the outcome of the run,
	/// such as <see cref="CodeActionRunOutcome.AlreadyRunning"/>, which a menu can show.
	/// </remarks>
	bool TryOpen(IReadOnlyList<CodeAction> actions, Point anchor, Func<CodeAction, Task<CodeActionRunOutcome>> runAsync);

	/// <summary>Shows other actions in the open menu without closing it.</summary>
	/// <param name="actions">The actions to present, in order, as <see cref="TryOpen"/> takes them.</param>
	/// <returns>
	/// <see langword="true"/> when the open menu now shows the actions; <see langword="false"/> when the menu
	/// is not open or cannot change its actions in place, which the presenter answers by closing it.
	/// </returns>
	/// <remarks>
	/// The menu keeps the keyboard focus and the user's place:
	/// the item the user is on stays when an action of the same title is still offered, and a menu
	/// that cannot do that returns <see langword="false"/> instead. The callback of <see cref="TryOpen"/> serves
	/// the new actions.
	/// </remarks>
	bool TryRefresh(IReadOnlyList<CodeAction> actions);

	/// <summary>Closes the menu when it is open.</summary>
	void Close();
}
