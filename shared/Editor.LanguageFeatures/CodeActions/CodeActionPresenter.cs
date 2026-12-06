using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>
/// Presents the actions of a <see cref="CodeActionController"/> in a text area, through an indicator margin and a menu.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The presenter must be created and used on the thread that owns the text area. It owns the <see cref="Margin"/>
/// and the menu, not the controller.
/// </description>
/// </item>
/// <item>
/// <description>
/// Disposing the presenter closes the menu and detaches from the controller. The host disposes the controller
/// and removes the margin when the editor is torn down.
/// </description>
/// </item>
/// <item>
/// <description>
/// A menu shows the action set that was published when it opened. When the controller
/// replaces or clears that set, the presenter closes the menu, so its items always belong to the current set,
/// unless a <see cref="CodeActionController.Changed"/> handler reopened it with the new set.
/// </description>
/// </item>
/// <item>
/// <description>
/// With <see cref="CodeActionMenuOptions.RefreshOpenMenu"/>, a replaced set that still holds actions changes
/// the items of the open menu instead.
/// </description>
/// </item>
/// <item>
/// <description>
/// The menu opens at the indicator, or at a point that the host gives, and it is a context menu
/// unless <see cref="CodeActionPresentationOptions.MenuFactory"/> replaces it.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class CodeActionPresenter : IDisposable
{
	private readonly TextArea _textArea;

	[SuppressMessage(
		"Performance",
		"CA1859:Use concrete types when possible for improved performance",
		Justification = "Shared presenter code holds the neutral dispatcher interface, never the engine adapter."
	)]
	private readonly IUiDispatcher _dispatcher;

	private readonly CodeActionController _controller;
	private readonly CodeActionMenuOptions _menuOptions;
	private readonly ICodeActionMenu _menu;

	// The action set the open menu was created for; compared by reference, because every publish creates a new snapshot.
	private IReadOnlyList<CodeAction>? _shownActions;
	private bool _isDisposed;

	/// <param name="textArea">The text area the margin and the menu belong to.</param>
	/// <param name="controller">The controller whose actions the presenter shows.</param>
	/// <param name="presentation">
	/// The menu presentation options,
	/// or <see langword="null"/> for <see cref="CodeActionPresentationOptions.Default"/>.
	/// </param>
	/// <param name="hooks">
	/// The optional hooks that restyle the menu and its items, or <see langword="null"/> for the plain menu.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/> or <paramref name="controller"/> is <see langword="null"/>, or the menu options
	/// of <paramref name="presentation"/> are <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	public CodeActionPresenter(
		TextArea textArea,
		CodeActionController controller,
		CodeActionPresentationOptions? presentation = null,
		CodeActionMenuHooks? hooks = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(controller);

		presentation ??= CodeActionPresentationOptions.Default;

		// The presenter touches the text area's visual tree and hosts the menu directly, so creating it off the text area's thread is a caller error.
		textArea.Dispatcher.VerifyAccess();

		if (presentation.MenuFactory is { } menuFactory)
		{
			_menu = menuFactory(textArea) ?? throw new InvalidOperationException("The menu factory of the presentation options returned null.");
		}
		else
		{
			_menu = new CodeActionMenuPresenter(
				textArea,
				presentation,
				configureMenu: hooks?.ConfigureMenu,
				configureMenuItem: hooks?.ConfigureMenuItem
			);
		}

		_textArea = textArea;
		_dispatcher = UiDispatcher.From(textArea.Dispatcher);
		_controller = controller;
		_menuOptions = presentation.MenuOptions;

		Margin = new CodeActionMargin(controller, presenter: this);

		controller.Changed += HandleControllerChanged;
	}

	/// <summary>The margin that renders the indicator for the controller's current context.</summary>
	/// <remarks>
	/// The margin shows the indicator when it is added to the text area's left margins;
	/// it repaints itself when the controller reports a change. Disposing the presenter does not remove the margin
	/// from the text area, so the host removes it when the editor is torn down.
	/// </remarks>
	public CodeActionMargin Margin { get; }

	/// <summary>Whether a menu created by this presenter is open.</summary>
	public bool IsMenuOpen => _menu.IsOpen;

	/// <summary>
	/// Opens the actions menu for the current context, anchored at the indicator line, when actions are available.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the menu opened; otherwise, <see langword="false"/> because no actions are available
	/// or the editor is not connected to a presentation source.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the text area's thread.</exception>
	public bool TryOpenMenu()
	{
		if (_isDisposed)
			return false;

		_textArea.Dispatcher.VerifyAccess();

		// The anchor is computed from the text-area visual tree, so the connectivity refusal must run
		// before it: a disconnected editor has no presentation source to translate against.
		if (!CodeActionMenuSeam.CanOpenMenu(_textArea))
			return false;

		// Without actions there is nothing to open, and GetIndicatorAnchor walks the visual tree, so the
		// no-actions refusal runs before the anchor is computed.
		if (!_controller.HasActions)
			return false;

		int indicatorLineNumber = GetIndicatorLineNumber();

		return TryOpenMenu(indicatorLineNumber, GetIndicatorAnchor(indicatorLineNumber));
	}

	/// <summary>
	/// Opens the actions menu for the current context, anchored at the specified position, when actions are available.
	/// </summary>
	/// <param name="anchor">The menu's top-left position in the text area's coordinate space.</param>
	/// <returns>
	/// <see langword="true"/> when the menu opened; otherwise, <see langword="false"/> because no actions are available
	/// or the editor is not connected to a presentation source.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the text area's thread.</exception>
	/// <remarks>
	/// A host opens the actions of a controller whose context is not the caret, such as a diagnostic's, where the host
	/// has no line to name and the position is the only place the menu can open at.
	/// </remarks>
	public bool TryOpenMenu(Point anchor) => TryOpenMenu(GetIndicatorLineNumber(), anchor);

	/// <summary>
	/// Opens the actions menu for the specified document line, anchored at the specified position, when the current
	/// context's actions are available for that line.
	/// </summary>
	/// <param name="lineNumber">The one-based document line the action context belongs to.</param>
	/// <param name="anchor">The menu's top-left position in the text area's coordinate space.</param>
	/// <returns>
	/// <see langword="true"/> when the menu opened; otherwise, <see langword="false"/> because no actions are available
	/// for the line or the editor is not connected to a presentation source.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the text area's thread.</exception>
	/// <remarks>
	/// This is the entry point for a host-owned
	/// indicator or trigger gesture: the host opens the menu at its own click position instead of the caret
	/// by passing the line the indicator belongs to and a position in the text area's coordinate space.
	/// The presenter owns the menu. A host customizes the default menu through <see cref="CodeActionMenuHooks"/>,
	/// or replaces
	/// it with an <see cref="ICodeActionMenu"/> through <see cref="CodeActionPresentationOptions.MenuFactory"/>,
	/// and the presenter keeps the anchoring and the lifetime either way.
	/// </remarks>
	public bool TryOpenMenu(int lineNumber, Point anchor)
	{
		if (_isDisposed)
			return false;

		_textArea.Dispatcher.VerifyAccess();

		if (!_controller.HasActions || lineNumber != GetIndicatorLineNumber() || !CodeActionMenuSeam.CanOpenMenu(_textArea))
			return false;

		IReadOnlyList<CodeAction> actions = _controller.Actions;

		bool opened = _menu.TryOpen(actions, anchor, runAsync: RunActionAsync);

		_shownActions = opened ? actions : null;

		// A host hook that runs while the menu opens can replace or clear the controller's set before the menu is tracked, which the change
		// handler cannot see, so the opened menu is checked against the current set once more.
		if (opened && !ReferenceEquals(actions, _controller.Actions))
		{
			CloseMenuWhenStale();
			return false;
		}

		return opened;
	}

	/// <summary>
	/// Requests the actions for the current context, and then opens the actions menu anchored at the indicator line
	/// when actions are available.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes with <see langword="true"/> when the menu opened; otherwise, <see langword="false"/> because
	/// no actions are available, the editor is not connected to a presentation source, or the presenter was disposed.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the text area's thread; the returned task faults.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled; the returned task is canceled and no menu opens.
	/// </exception>
	/// <remarks>
	/// A host that opens the menu on a gesture, where the controller has not asked for the actions of the current
	/// context yet, awaits this instead of pairing <see cref="CodeActionController.RequestAsync(CancellationToken)"/> with
	/// <see cref="TryOpenMenu()"/>. A controller that a <see cref="DiagnosticQuickFixController"/> owns has no context to
	/// request until a diagnostic is pinned, so a host asks that controller instead, as
	/// <see cref="DiagnosticQuickFixPresenter"/> does.
	/// </remarks>
	public async Task<bool> OpenMenuAsync(CancellationToken cancellationToken)
	{
		if (_isDisposed)
			return false;

		_textArea.Dispatcher.VerifyAccess();

		await _controller.RequestAsync(cancellationToken).ConfigureAwait(true);

		return TryOpenMenu();
	}

	/// <summary>
	/// Requests the actions for the current context, and then opens the actions menu anchored at the specified position
	/// when actions are available.
	/// </summary>
	/// <param name="anchor">The menu's top-left position in the text area's coordinate space.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A task that completes with <see langword="true"/> when the menu opened; otherwise, <see langword="false"/> because
	/// no actions are available, the editor is not connected to a presentation source, or the presenter was disposed.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the text area's thread; the returned task faults.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled; the returned task is canceled and no menu opens.
	/// </exception>
	/// <remarks>
	/// Only this overload takes the token as an optional parameter, because it has the most parameters of the two.
	/// </remarks>
	public async Task<bool> OpenMenuAsync(Point anchor, CancellationToken cancellationToken = default)
	{
		if (_isDisposed)
			return false;

		_textArea.Dispatcher.VerifyAccess();

		await _controller.RequestAsync(cancellationToken).ConfigureAwait(true);

		return TryOpenMenu(anchor);
	}

	/// <summary>Closes the actions menu when it is open.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the text area's thread.</exception>
	public void CloseMenu()
	{
		if (_isDisposed)
			return;

		_textArea.Dispatcher.VerifyAccess();

		_menu.Close();
	}

	/// <summary>Closes the menu and detaches from the controller.</summary>
	/// <remarks>
	/// The controller, the margin, and the text area stay
	/// as they are. A call after disposal does nothing, and every open member then returns <see langword="false"/>.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_shownActions = null;

		_controller.Changed -= HandleControllerChanged;
		_menu.Dispose();
	}

	/// <summary>
	/// Translates a click in the margin to the anchor of the actions menu in the text area's coordinate space.
	/// </summary>
	/// <param name="marginPoint">The click position in the margin's coordinate space.</param>
	/// <param name="anchor">The anchor of the menu when the translation succeeded.</param>
	/// <returns><see langword="true"/> when the anchor was computed; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetMarginAnchor(Point marginPoint, out Point anchor)
	{
		anchor = default;

		// The margin point is translated against the visual tree, so the connectivity refusal must run
		// before the translation.
		if (!CodeActionMenuSeam.CanOpenMenu(_textArea))
			return false;

		// A failed translation (the margin is not connected to the text area) means there is no anchor to
		// open the menu at, so the click is refused instead of anchoring at the text-view top.
		if (!CodeActionMenuSeam.TryTranslatePoint(source: Margin, point: marginPoint, target: _textArea, translated: out Point areaPoint))
			return false;

		anchor = new Point(
			CodeActionMenuSeam.GetTextViewOrigin(_textArea).X + _menuOptions.AnchorHorizontalOffset,
			areaPoint.Y + _menuOptions.MarginAnchorVerticalOffset
		);

		return true;
	}

	// The menu is the host's when a factory supplies it, and it may call from any thread, so the action starts on the thread of the text area,
	// where the controller requires it. A call from that thread runs inline.
	private async Task<CodeActionRunOutcome> RunActionAsync(CodeAction item)
	{
		if (_isDisposed)
			return CodeActionRunOutcome.Canceled;

		Task<CodeActionRunOutcome> execution = Task.FromResult(CodeActionRunOutcome.Unknown);

		await _dispatcher.InvokeAsync(() => execution = _controller.RunAsync(item)).ConfigureAwait(true);

		return await execution.ConfigureAwait(true);
	}

	// The controller raises its change notification on the text area's thread, except for a disposal that another thread runs, which posts the check.
	private void HandleControllerChanged(object? sender, EventArgs e)
	{
		if (_isDisposed)
			return;

		if (_dispatcher.CheckAccess())
			CloseMenuWhenStale();
		else
			_dispatcher.Post(CloseMenuWhenStale);
	}

	// The menu presents the set it opened with; any other published set, including the empty one, makes its items stale.
	private void CloseMenuWhenStale()
	{
		if (_isDisposed)
			return;

		if (_menu.IsOpen && !ReferenceEquals(_shownActions, _controller.Actions))
		{
			if (_menuOptions.RefreshOpenMenu && _controller.HasActions && _menu.TryRefresh(_controller.Actions))
				_shownActions = _controller.Actions;
			else
				_menu.Close();
		}

		// A closed menu presents no set, whether it closed by itself or this call closed it, so the presenter releases the set and its payloads.
		if (!_menu.IsOpen)
			_shownActions = null;
	}

	private int GetIndicatorLineNumber()
	{
		IReadOnlyList<int> lineNumbers = _controller.GetMarkedLineNumbers();
		return lineNumbers.Count > 0 ? lineNumbers[0] : 0;
	}

	private Point GetIndicatorAnchor(int indicatorLineNumber)
	{
		Point origin = CodeActionMenuSeam.GetTextViewOrigin(_textArea);
		double y = origin.Y;
		TextView textView = _textArea.TextView;

		if (indicatorLineNumber > 0 && textView.VisualLinesValid && textView.GetVisualLine(indicatorLineNumber) is VisualLine line)
			y += line.VisualTop - textView.VerticalOffset;

		return new Point(origin.X + _menuOptions.AnchorHorizontalOffset, y + _menuOptions.CaretAnchorVerticalOffset);
	}
}
