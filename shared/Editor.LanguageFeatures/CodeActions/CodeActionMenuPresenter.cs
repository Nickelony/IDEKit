using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using AvaloniaEdit.Editing;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using ICSharpCode.AvalonEdit.Editing;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>
/// Creates and manages the single code-action menu of a text area, which opens at the requested point and returns
/// the focus when it closes.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The presenter must be created and used on the thread that owns the text area. Opening a menu replaces an open menu.
/// </description>
/// </item>
/// <item>
/// <description>
/// The menu takes the keyboard focus while it is open, as standard menu behavior does. The element that had focus
/// before the menu opened gets it back when the menu closes, so a margin click never moves the caret, and the editor
/// keeps working after the menu closes.
/// </description>
/// </item>
/// <item>
/// <description>
/// A refresh replaces the items of the open menu and gives the focus to an item of the new set, so the focus
/// never passes through the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// The items are the standard <see cref="MenuItem"/> containers, so the selection highlight follows the platform menu
/// highlight like the package's other windows. The keyed style supplies the menu chrome colors only.
/// </description>
/// </item>
/// <item>
/// <description>
/// The optional item hook receives every created container before the menu opens, so a host can restyle an item
/// without replacing the menu pipeline.
/// </description>
/// </item>
/// <item>
/// <description>
/// The optional run hook receives the action and the outcome of each chosen action, so a host can tell the user why
/// nothing changed.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class CodeActionMenuPresenter : ICodeActionMenu
{
	/// <summary>The name that assistive technology reads for the menu.</summary>
	internal const string MenuAutomationName = "Code actions";

	private readonly TextArea _textArea;
	private readonly double _maxHeight;
	private readonly Action<ContextMenu>? _configureMenu;
	private readonly Action<MenuItem, CodeAction>? _configureMenuItem;
	private readonly Action<CodeAction, CodeActionRunOutcome>? _actionRun;

	// The items that the menu holds for the actions of the open set, so a refresh replaces them and leaves the items a host hook added.
	private readonly List<(MenuItem Item, CodeAction Action)> _actionItems = [];

	private ContextMenu? _menu;
	private Func<CodeAction, Task<CodeActionRunOutcome>>? _runAsync;
	private IInputElement? _focusedBeforeOpen;
	private bool _isDisposed;

	/// <param name="textArea">The text area the menu belongs to and focus returns to.</param>
	/// <param name="presentation">The menu presentation options.</param>
	/// <param name="configureMenu">The optional host hook invoked before a menu opens.</param>
	/// <param name="configureMenuItem">The optional host hook invoked for every created item.</param>
	/// <param name="actionRun">The optional host hook that receives the outcome of an action the user chose.</param>
	internal CodeActionMenuPresenter(
		TextArea textArea,
		CodeActionPresentationOptions presentation,
		Action<ContextMenu>? configureMenu,
		Action<MenuItem, CodeAction>? configureMenuItem,
		Action<CodeAction, CodeActionRunOutcome>? actionRun
	)
	{
		_textArea = textArea;

		_maxHeight = presentation.MenuOptions.MaxHeight;
		_configureMenu = configureMenu;
		_configureMenuItem = configureMenuItem;
		_actionRun = actionRun;
	}

	/// <inheritdoc/>
	public bool IsOpen => _menu is not null;

	/// <inheritdoc/>
	/// <returns>
	/// <see langword="true"/> when the menu was created, shown,
	/// and is still open; otherwise, <see langword="false"/> when the presenter has been disposed or the host closed
	/// the menu while opening it.
	/// </returns>
	public bool TryOpen(IReadOnlyList<CodeAction> actions, Point anchor, Func<CodeAction, Task<CodeActionRunOutcome>> runAsync)
	{
		if (_isDisposed)
			return false;

		Close();

		var menu = new ContextMenu { MaxHeight = _maxHeight };

		AutomationProperties.SetName(menu, MenuAutomationName);
		CodeActionMenuSeam.ApplyStyle(menu);
		CodeActionMenuSeam.ApplyPlacement(menu, _textArea, anchor);

		_actionItems.AddRange(CreateItems(actions, runAsync));

		foreach ((MenuItem item, _) in _actionItems)
			menu.Items.Add(item);

		try
		{
			_configureMenu?.Invoke(menu);
		}
		catch
		{
			// A menu that never became tracked leaves nothing for a close to clear, so the items would stay and make every later open fail.
			_actionItems.Clear();
			throw;
		}

		menu.Closed += HandleMenuClosed;
		_focusedBeforeOpen = CodeActionMenuSeam.GetFocusedElement(_textArea);
		_runAsync = runAsync;
		_menu = menu;

		try
		{
			CodeActionMenuSeam.Open(menu, _textArea);
		}
		catch
		{
			// A failed show must not leave a menu tracked that never became visible.
			HandleMenuClosed(menu, EventArgs.Empty);
			throw;
		}

		// The host open callback can close the menu synchronously (for example on a placement failure), which
		// untracks it; reporting success only when the menu is still tracked keeps the caller's state truthful.
		if (!ReferenceEquals(_menu, menu))
			return false;

		CodeActionMenuSeam.FocusFirstItem(menu);

		return true;
	}

	/// <inheritdoc/>
	public bool TryRefresh(IReadOnlyList<CodeAction> actions)
	{
		if (_isDisposed || _menu is not { } menu || _runAsync is not { } runAsync)
			return false;

		// The item the user is on is read before the items change, and the new item of the same title takes the focus, else the first one. A menu
		// that holds the focus itself, as the WPF one does until a key moves to an item, keeps it, because the replacement leaves it where it was.
		MenuItem? current = CodeActionMenuSeam.GetCurrentItem(menu, [.. _actionItems.Select(entry => entry.Item)]);
		int currentIndex = current is null ? -1 : _actionItems.FindIndex(entry => ReferenceEquals(entry.Item, current));
		string? currentTitle = currentIndex < 0 ? null : _actionItems[currentIndex].Action.Title;

		List<(MenuItem Item, CodeAction Action)> stale = [.. _actionItems];
		int position = stale.Count > 0 ? menu.Items.IndexOf(stale[0].Item) : menu.Items.Count;

		_actionItems.Clear();
		_actionItems.AddRange(CreateItems(actions, runAsync));

		// The new items stand beside the stale ones while the focus moves, because an engine hands the focus of a removed item to the editor
		// that held it before the menu opened.
		for (int index = 0; index < _actionItems.Count; index++)
			menu.Items.Insert(position + stale.Count + index, _actionItems[index].Item);

		if (_actionItems.Count > 0 && current is not null)
		{
			int targetIndex = currentTitle is null
				? -1
				: _actionItems.FindIndex(entry => string.Equals(entry.Action.Title, currentTitle, StringComparison.Ordinal));

			CodeActionMenuSeam.FocusItem(menu, _actionItems[Math.Max(targetIndex, 0)].Item);
		}

		foreach ((MenuItem item, _) in stale)
			menu.Items.Remove(item);

		return true;
	}

	/// <inheritdoc/>
	public void Close()
	{
		ContextMenu? menu = _menu;

		if (menu is null)
			return;

		CodeActionMenuSeam.Close(menu);

		// Closing normally raises Closed, which untracks the menu; a menu that never became visible
		// (or was closed externally) is untracked defensively so it cannot leak into the next open.
		if (ReferenceEquals(_menu, menu))
			HandleMenuClosed(menu, EventArgs.Empty);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		Close();
	}

	private List<(MenuItem Item, CodeAction Action)> CreateItems(
		IReadOnlyList<CodeAction> actions,
		Func<CodeAction, Task<CodeActionRunOutcome>> runAsync
	)
	{
		List<(MenuItem Item, CodeAction Action)> items = [];

		for (int index = 0; index < actions.Count; index++)
		{
			CodeAction item = actions[index];

			// The header is a text element (not a string) so action titles are never parsed for
			// access keys, and a preferred action stands out without changing what the item does.
			var header = new TextBlock { Text = item.Title };

			if (item.IsPreferred)
				header.FontWeight = FontWeights.Bold;

			// The item is named by its title, because the Avalonia automation peer reports no name for a text element as header, and a screen
			// reader and a drive tool read that name.
			var menuItem = new MenuItem { Header = header };
			AutomationProperties.SetName(menuItem, item.Title);

			// A submenu opens its children and runs nothing itself, so only an action without children is invoked.
			if (item.Children.Count > 0)
			{
				foreach ((MenuItem child, _) in CreateItems(item.Children, runAsync))
					menuItem.Items.Add(child);
			}
			else
			{
				menuItem.Click += (_, _) => _ = RunItemAsync(item, runAsync);
			}

			_configureMenuItem?.Invoke(menuItem, item);
			items.Add((menuItem, item));
		}

		return items;
	}

	// The click discards the task, so the outcome reaches the host only through the hook, on the thread of the click.
	private async Task RunItemAsync(CodeAction action, Func<CodeAction, Task<CodeActionRunOutcome>> runAsync)
	{
		CodeActionRunOutcome outcome = await runAsync(action).ConfigureAwait(true);

		if (!_isDisposed)
			_actionRun?.Invoke(action, outcome);
	}

	private void HandleMenuClosed(object? sender, EventArgs e)
	{
		ContextMenu? menu = _menu;

		if (menu is null || (sender is ContextMenu closedMenu && !ReferenceEquals(closedMenu, menu)))
			return;

		menu.Closed -= HandleMenuClosed;
		_menu = null;
		_runAsync = null;

		_actionItems.Clear();

		RestoreFocus();
	}

	private void RestoreFocus()
	{
		IInputElement? previousFocus = _focusedBeforeOpen;
		_focusedBeforeOpen = null;

		if (!_textArea.IsVisible)
			return;

		if (!CodeActionMenuSeam.TryFocus(previousFocus))
			_textArea.Focus();
	}
}
