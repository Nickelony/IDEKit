#if AVALONIA
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Nickelony.Toolkit.Theming.Wpf;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows the rows of a tree list controller as a virtualized list with an expander,
/// an inline rename box, selection, keys, and drag and drop.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The view draws only the rows of its viewport, a few elements reused for whichever rows are on screen, so a tree
/// of a million rows costs the same as one of a hundred.
/// </description>
/// </item>
/// <item><description>Every row has the same height.</description></item>
/// <item>
/// <description>
/// The view reads <see cref="ITreeListController.GetRows"/> whenever the controller raises its state change,
/// and it reports the clicks, keys and drags of the user to the controller and to the drag coordinator,
/// which hold all the meaning.
/// </description>
/// </item>
/// <item>
/// <description>
/// Drag and drop works within the tree, between trees and windows, and with the operating system.
/// </description>
/// </item>
/// <item><description>The view is a lookless control.</description></item>
/// <item>
/// <description>
/// The look is a key of <see cref="TreeListResourceKeys"/> or a standard property of the control, and a host restyles
/// the rows through <see cref="TreeListRowElement"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names <c>PART_Canvas</c> (a canvas that holds the rows, the boxes and the drop indicator),
/// <c>PART_VerticalScroll</c> (a scroll bar), <c>PART_RenameInput</c> and <c>PART_FilterInput</c> (text boxes),
/// <c>PART_RenameMessageFrame</c> (a border) and <c>PART_RenameMessage</c> (a text block).
/// </description>
/// </item>
/// <item>
/// <description>
/// A template that lacks a part leaves its behavior off, and a template without the canvas shows no rows and logs
/// one warning for the type.
/// </description>
/// </item>
/// <item>
/// <description>
/// The states of the rename
/// box and the filter box are <see cref="HasEditError"/>, <see cref="HasEditWarning"/> and <see cref="HasNoMatches"/>:
/// WPF templates trigger on the properties, and Avalonia themes select the pseudo-classes <c>:has-edit-error</c>,
/// <c>:has-edit-warning</c> and <c>:has-no-matches</c>.
/// </description>
/// </item>
/// <item><description>The view must be created and used on the thread of its toolkit.</description></item>
/// <item>
/// <description>
/// Disposing it detaches it from the controller and the coordinator; it does not dispose them.
/// </description>
/// </item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md">guide</see> describes the keys
/// and the drag and drop.
/// </remarks>
public sealed partial class TreeListView : IDisposable
{
	// What a point answers when it is on a row that the user saw and that left the list, which is no empty space.
	private const int MovedRow = -2;

	internal const string CanvasPartName = "PART_Canvas";
	internal const string VerticalScrollPartName = "PART_VerticalScroll";
	internal const string RenameInputPartName = "PART_RenameInput";
	internal const string RenameMessageFramePartName = "PART_RenameMessageFrame";
	internal const string RenameMessagePartName = "PART_RenameMessage";
	internal const string FilterInputPartName = "PART_FilterInput";

	private const double WheelRows = 3.0;

	private readonly ITreeListDragCoordinator? _coordinator;
	private readonly Action<Exception>? _reportFault;
	private readonly Func<Element, object?, SystemDragRequest, Task<TransferEffects>> _startDragAsync;
	private readonly TreeListInputHooks _hooks;
	private readonly List<TreeListRowElement> _visuals = [];
	private readonly DragPreviewPresenter _preview = new();

	private TreeListRenameOverlay? _rename;
	private TreeListFilterOverlay? _filter;
	private TreeListDropOverlay? _drop;

	private Func<string?, string?>? _getIconGlyph;
	private Func<TreeListRow, object?>? _iconFactory;
	private object[] _icons = [];
	private bool _isIconRefreshNeeded;
	private double _maxOffset;

	// The place of the chevron, resolved by each refresh, so no row and no pointer move looks the key up.
	private double _expanderWidth = TreeListRowElement.ExpanderWidth;

	private bool _hasFocus;
	private bool _isFilterFocusPending;
	private string? _pendingFilterText;
	private bool _isUpdatingScrollBar;
	private bool _isDisposed;

	private int _lastCurrentRowIndex = -1;
	private object? _lastCurrentKey;

	private int _lastBoundRowCount = -1;
	private int _lastShownParts;

	private List<TreeListRowElement> _topLevelRows = [];

	private int _pressedRow = -1;
	private IReadOnlyList<TreeListRow> _drawnRows = [];
	private int _drawnFirstRow;
	private int _drawnWindow;

	private double _pressX;
	private double _pressY;

	private object? _triggerEvent;
	private bool _isDragging;

	// Counts the drag input that reached the view, so a leave that was posted knows whether an over or a drop came after it.
	private int _dragEpoch;

	private double _pointerX;
	private double _pointerY;

	private IDisposable? _tick;

	/// <summary>Creates a view over a controller.</summary>
	/// <param name="controller">The controller whose rows the view shows.</param>
	/// <param name="dragCoordinator">
	/// The coordinator of the drags out of and into the tree, or <see langword="null"/> for a tree with no drag
	/// and drop.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure the view contained, such as a commit of the rename box or a drop that threw.
	/// It runs on the thread of the view and must not throw. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="controller"/> is <see langword="null"/>.</exception>
	public TreeListView(ITreeListController controller, ITreeListDragCoordinator? dragCoordinator = null, Action<Exception>? reportFault = null)
		: this(controller, dragCoordinator, reportFault, startDragAsync: SystemDrag.StartAsync) { }

	// The drag of the operating system is a modal loop, so a test replaces it with a collaborator that plays the part of the system.
	internal TreeListView(
		ITreeListController controller,
		ITreeListDragCoordinator? dragCoordinator,
		Action<Exception>? reportFault,
		Func<Element, object?, SystemDragRequest, Task<TransferEffects>> startDragAsync
	)
	{
		ArgumentNullException.ThrowIfNull(controller);
		ArgumentNullException.ThrowIfNull(startDragAsync);

		_startDragAsync = startDragAsync;
		Controller = controller;

		_coordinator = dragCoordinator;
		_reportFault = reportFault;

		_hooks = new TreeListInputHooks
		{
			Pressed = HandlePressed,
			Moved = HandleMoved,
			Released = HandleReleased,
			CaptureLost = HandleCaptureLost,
			Wheel = HandleWheel,
			Key = HandleKey,
			DragOver = HandleDragOver,
			DragLeave = HandleDragLeave,
			Drop = HandleDrop,
		};

		TreeListSeam.SetFocusable(this);
		TreeListSeam.SetAccessibleName(this, Controller.AccessibleName);

		TreeListSeam.AttachKeyInput(this, _hooks);
		TreeListSeam.AttachFocus(this, HandleFocusChanged);

		Controller.StateChanged += HandleStateChanged;
		Controller.FilterInputRequested += HandleFilterInputRequested;

		if (_coordinator is not null)
			_coordinator.StateChanged += HandleDragStateChanged;

		TrackExpanderFontSize();
	}

	/// <summary>
	/// The function that maps the icon key of a row to the text that the view draws as its icon,
	/// or <see langword="null"/> to draw no icon.
	/// </summary>
	/// <remarks>
	/// The text can be an emoji or a glyph of an icon font. A host that wants images, or icons it draws itself, sets
	/// <see cref="IconFactory"/>, which this function backs up for each row where the factory returns
	/// <see langword="null"/>.
	/// </remarks>
	public Func<string?, string?>? GetIconGlyph
	{
		get => _getIconGlyph;
		set
		{
			_getIconGlyph = value;
			_isIconRefreshNeeded = true;

			Refresh();
		}
	}

	/// <summary>
	/// The function that creates the icon of a row from the row, or <see langword="null"/> to draw only
	/// the glyphs that <see cref="GetIconGlyph"/> returns; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host maps <see cref="TreeListRow.Key"/> or <see cref="TreeListItemDescriptor.IconKey"/> to its own icons, such as
	/// the images of an icon library or the icons that the shell shows for a file. The function returns the content of
	/// the icon presenter: an <c>ImageSource</c> in WPF or an <c>IImage</c> in Avalonia, which the default template draws
	/// at its own size up to the width of the icon column, an element, or any value that the template of a host draws.
	/// It returns <see langword="null"/> to fall back to <see cref="GetIconGlyph"/> for that row.
	/// </para>
	/// <para>
	/// The view calls the function when a row comes into view,
	/// and again when a row on screen changes its <see cref="TreeListRow.Key"/>, <see cref="TreeListRow.Kind"/>,
	/// <see cref="TreeListRow.IsExpanded"/> or <see cref="TreeListItemDescriptor.IconKey"/>, not for each draw,
	/// so scrolling calls it only for the rows that arrive. A host caches one frozen image for each
	/// <see cref="TreeListItemDescriptor.IconKey"/> and returns it for every row of that key. It may create an element
	/// for each call or cache one for each <see cref="TreeListRow.Key"/>, never for each icon key, because two visible rows
	/// of one kind share an icon key and an element has one place. The view takes an element out of the place that
	/// shows it before another place shows it. Setting this property
	/// or <see cref="GetIconGlyph"/> calls the function again for every visible row, so a host that changes
	/// what the function returns sets the property again.
	/// </para>
	/// </remarks>
	public Func<TreeListRow, object?>? IconFactory
	{
		get => _iconFactory;
		set
		{
			_iconFactory = value;
			_isIconRefreshNeeded = true;

			Refresh();
		}
	}

	/// <summary>The index of the first row that is at least partly in the viewport.</summary>
	public int FirstVisibleRow => (int)(ScrollOffset / RowHeight);

	/// <summary>The number of rows the viewport holds, counting a row that is cut off at the bottom.</summary>
	public int VisibleRowCount => CanvasPart is null ? 0 : (int)Math.Ceiling(TreeListSeam.GetHeight(CanvasPart) / RowHeight);

	/// <summary>
	/// The canvas and the scroll bar of the applied template, which a test reads; each is <see langword="null"/>
	/// while the template lacks it.
	/// </summary>
	internal Canvas? CanvasPart { get; private set; }

	internal ScrollBar? VerticalScrollPart { get; private set; }

	/// <summary>
	/// The number of row elements in use, which stays near the height of the viewport however long the list is.
	/// </summary>
	internal int RealizedRowCount => _visuals.Count(visual => visual.RowIndex >= 0);

	/// <summary>
	/// The number of times a template was applied to a row element, which stays at the number of elements
	/// while the list scrolls.
	/// </summary>
	internal int RowTemplateApplyCount => _visuals.Sum(visual => visual.TemplateApplyCount);

	/// <summary>Whether the inline rename box is open.</summary>
	internal bool IsRenameOpen => _rename?.IsOpen == true;

	/// <summary>The inline rename box, which a test types into.</summary>
	internal TreeListRenameOverlay RenameBox => _rename ?? throw new InvalidOperationException("The template has no rename box.");

	/// <summary>The filter box, which a test types into.</summary>
	internal TreeListFilterOverlay FilterBox => _filter ?? throw new InvalidOperationException("The template has no filter box.");

	/// <summary>Whether a request to type a filter waits for the template, which a test reads.</summary>
	internal bool IsFilterFocusPending => _isFilterFocusPending;

	/// <summary>The controller whose rows the view shows, which the automation peers act through.</summary>
	internal ITreeListController Controller { get; }

	/// <summary>
	/// The children that assistive technology reads directly inside the list: the rows on screen that nest
	/// under no other row on screen, then the scroll bar and the boxes that are open.
	/// </summary>
	/// <remarks>
	/// The other rows nest under those, as <see cref="TreeListRowPlacement.Rows"/> says. The visual tree also holds
	/// the spare row elements and the closed boxes, which assistive technology has no use for.
	/// </remarks>
	internal IEnumerable<Element> AutomationChildren
	{
		get
		{
			foreach (TreeListRowElement row in _topLevelRows)
				yield return row;

			if (VerticalScrollPart is not null && _maxOffset > 0.0)
				yield return VerticalScrollPart;

			if (_rename is { IsOpen: true })
				yield return _rename.EditBox;

			if (_filter is { IsOpen: true })
				yield return _filter.FilterBox;
		}
	}

	/// <summary>The row elements that show a row now, in the order of their slots.</summary>
	internal IEnumerable<TreeListRowElement> RealizedRows => _visuals.Where(visual => visual.RowIndex >= 0);

	/// <summary>The offset of the viewport from the top of the list.</summary>
	internal double ScrollOffset { get; private set; }

	/// <summary>Scrolls the list so that a row is in the viewport.</summary>
	/// <param name="rowIndex">The zero-based index of the row to bring into the viewport.</param>
	public void ScrollIntoView(int rowIndex)
	{
		EnsureVisible(rowIndex);
		Refresh();
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new TreeListViewAutomationPeer(this);

	/// <summary>Stops listening to the controller and the coordinator and closes the drag preview.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		// The posted leave of a view that was disposed ends nothing afterwards, so it cannot end the hover of the next view of that coordinator.
		_dragEpoch++;
		_isDisposed = true;

		Controller.StateChanged -= HandleStateChanged;
		Controller.FilterInputRequested -= HandleFilterInputRequested;

		if (_coordinator is not null)
			_coordinator.StateChanged -= HandleDragStateChanged;

		StopTick();

		// A drag that is over this tree leaves it, so the coordinator that the host may hand to another view does not keep the hover. A
		// coordinator of the host that throws costs the view nothing else.
		try
		{
			_coordinator?.HandleDragLeave();
		}
		catch (Exception exception)
		{
			_reportFault?.Invoke(exception);
		}

		_preview.Dispose();
		_icons = [];
	}

	// The icon of a row: what the host's factory creates, else the glyph text of its key, else nothing.
	private object CreateIcon(TreeListRow row) =>
		_iconFactory?.Invoke(row) ?? (object?)_getIconGlyph?.Invoke(row.Descriptor.IconKey) ?? string.Empty;

	// The icons of the rows on screen, in the order of the rows. A row that stays on screen keeps its icon, in the place it had or in another one,
	// so the factory of a host runs for the rows that arrive and not for each draw.
	private object[] GetIcons(IReadOnlyList<TreeListRow> rows, Canvas canvas)
	{
		bool isRefreshNeeded = _isIconRefreshNeeded;

		_isIconRefreshNeeded = false;

		if (_icons.Length < rows.Count)
			_icons = new object[Math.Max(rows.Count, _icons.Length * 2)];

		Dictionary<TreeListIconIdentity, object>? shown = null;

		for (int index = 0; index < rows.Count; index++)
		{
			TreeListRow row = rows[index];
			TreeListRowElement element = GetOrCreateVisual(index, canvas);
			object? icon = null;

			// A row that keeps its place keeps its icon, and a row that moved to another place takes the icon that the other place showed.
			if (!isRefreshNeeded)
			{
				if (element.Row is { } current && TreeListIconIdentity.Of(current) == TreeListIconIdentity.Of(row))
				{
					icon = element.IconContent;
				}
				else
				{
					shown ??= CollectShownIcons();
					shown.TryGetValue(TreeListIconIdentity.Of(row), out icon);
				}
			}

			_icons[index] = icon ?? CreateIcon(row);
		}

		// The icons of rows that are gone are dropped, so the view does not keep the images or elements of the host alive.
		Array.Clear(_icons, rows.Count, _icons.Length - rows.Count);

		return _icons;
	}

	private Dictionary<TreeListIconIdentity, object> CollectShownIcons()
	{
		Dictionary<TreeListIconIdentity, object> shown = [];

		foreach (TreeListRowElement visual in _visuals)
		{
			if (visual.Row is { } row)
				shown.TryAdd(TreeListIconIdentity.Of(row), visual.IconContent);
		}

		return shown;
	}

	internal void Refresh()
	{
		if (_isDisposed || CanvasPart is not { } canvas)
			return;

		ResolveExpander();

		double rowHeight = RowHeight;
		double indentWidth = IndentWidth;

		double height = TreeListSeam.GetHeight(canvas);
		double width = TreeListSeam.GetWidth(canvas);

		int current = Controller.CurrentRowIndex;

		_maxOffset = Math.Max(0.0, (Controller.RowCount * rowHeight) - height);

		if (current != _lastCurrentRowIndex)
		{
			object? currentKey = current >= 0 && Controller.GetRows(current, 1) is [{ } currentRow] ? currentRow.Key : null;

			// A current row whose index changed because rows came or went above it is the same row, so the view stays where it is.
			bool isSameRow = currentKey is not null && Equals(currentKey, _lastCurrentKey);

			if (current >= 0 && !isSameRow && !_isDragging && height > 0.0)
				EnsureVisible(current);

			_lastCurrentKey = currentKey;
		}

		_lastCurrentRowIndex = current;
		ScrollOffset = Math.Clamp(ScrollOffset, 0.0, _maxOffset);

		if (VerticalScrollPart is not null)
		{
			_isUpdatingScrollBar = true;
			TreeListSeam.SetScrollBar(bar: VerticalScrollPart, maximum: _maxOffset, viewport: height, value: ScrollOffset);
			TreeListSeam.SetVisible(VerticalScrollPart, _maxOffset > 0.0);
			_isUpdatingScrollBar = false;
		}

		TreeListViewLayout layout = new(
			RowHeight: rowHeight,
			IndentWidth: indentWidth,
			Width: width,
			ExpanderWidth: _expanderWidth
		);
		IReadOnlyList<TreeListRow> rows = Controller.GetRows(FirstVisibleRow, (int)Math.Ceiling(height / rowHeight) + 1);

		_drawnRows = rows;
		_drawnFirstRow = FirstVisibleRow;
		_drawnWindow = (int)Math.Ceiling(height / rowHeight) + 1;

		object[] icons = GetIcons(rows, canvas);

		// An element that a host caches has one parent, so the places that stop showing it let go of it before the place that shows it next
		// takes it, whichever place that is.
		for (int index = rows.Count; index < _visuals.Count; index++)
		{
			TreeListSeam.SetVisible(_visuals[index], false);
			_visuals[index].Clear();
		}

		for (int index = 0; index < rows.Count; index++)
			_visuals[index].ReleaseIcon(icons[index]);

		for (int index = 0; index < rows.Count; index++)
		{
			TreeListRowElement element = _visuals[index];
			TreeListRow row = rows[index];

			element.Bind(row, layout, listHasFocus: _hasFocus, iconContent: icons[index]);
			Canvas.SetLeft(element, 0.0);
			Canvas.SetTop(element, (row.Index * rowHeight) - ScrollOffset);
			TreeListSeam.SetVisible(element, true);
		}

		bool isTopLevelChanged = UpdateNesting(rows);

		double editRowInset = ResolveRowInset(ElementOfRow(Controller.Edit?.RowIndex ?? -1));

		_rename?.Update(state: Controller.Edit, layout with { RowInset = editRowInset }, offset: ScrollOffset);

		bool hadFilterFocus = _filter is { HasFocus: true };

		_filter?.Update(text: Controller.FilterText, rowCount: Controller.RowCount, layout, isEnabled: IsFilterBoxEnabled);

		// The scroll bar and the boxes are children of the list for assistive technology only while they show, so a change of which of them show
		// changes the children even when the rows stay the same.
		int shownParts = (_maxOffset > 0.0 ? 1 : 0) | (_rename is { IsOpen: true } ? 2 : 0) | (_filter is { IsOpen: true } ? 4 : 0);

		if (rows.Count != _lastBoundRowCount || isTopLevelChanged || shownParts != _lastShownParts)
		{
			_lastBoundRowCount = rows.Count;
			_lastShownParts = shownParts;

			TreeListSeam.InvalidateAutomationChildren(this);
		}

		UpdateDropOverlay(layout, height);

		// A box that hides while it holds the focus, as when the host turns it off, hands the focus to the list and not to nothing. The focus
		// changes the list, which refreshes it again, so this is the last step of the pass.
		if (hadFilterFocus && _filter is { IsOpen: false })
			FocusList();
	}

	// The template gives the view its parts. A template applied again replaces them, and the rows realized in the old canvas go with it.
	private void AttachParts(
		Canvas? canvas,
		ScrollBar? scrollBar,
		TextBox? renameBox,
		Border? renameMessageFrame,
		TextBlock? renameMessage,
		TextBox? filterBox
	)
	{
		_visuals.Clear();

		_topLevelRows = [];
		_lastBoundRowCount = -1;
		_lastShownParts = 0;

		_rename = null;
		_filter = null;
		_drop = null;

		CanvasPart = canvas;
		VerticalScrollPart = scrollBar;

		if (canvas is null)
			MissingTemplateReporter.ReportMissingPart(this, CanvasPartName);

		if (scrollBar is not null)
			TreeListSeam.AttachScrollBar(scrollBar, HandleScrolled);

		if (canvas is not null)
		{
			TreeListSeam.AttachSurfaceInput(canvas, _hooks);
			TreeListSeam.AttachSizeChanged(canvas, Refresh);

			_drop = new TreeListDropOverlay(canvas);

			if (renameBox is not null && renameMessageFrame is not null && renameMessage is not null)
			{
				_rename = new TreeListRenameOverlay(
					box: renameBox,
					messageFrame: renameMessageFrame,
					message: renameMessage,
					Controller,
					FocusList,
					reportFault: _reportFault,
					issueChanged: SetEditIssue
				);
			}

			if (filterBox is not null)
				_filter = new TreeListFilterOverlay(box: filterBox, Controller, FocusList, noMatchesChanged: SetNoMatches);
		}

		Refresh();

		// A template that has no filter box drops the request too, so a later template does not take the focus for it.
		if (_isFilterFocusPending)
		{
			_isFilterFocusPending = false;

			if (IsFilterBoxEnabled)
				_filter?.Focus();
		}
	}

	private void SetEditIssue(TreeListEditSeverity? severity)
	{
		HasEditError = severity == TreeListEditSeverity.Error;
		HasEditWarning = severity == TreeListEditSeverity.Warning;
	}

	private void SetNoMatches(bool hasNoMatches) => HasNoMatches = hasNoMatches;

	private TreeListRowElement GetOrCreateVisual(int slot, Canvas canvas)
	{
		while (_visuals.Count <= slot)
		{
			TreeListRowElement element = new(this);

			_visuals.Add(element);
			canvas.Children.Add(element);

			TreeListSeam.ApplyTemplate(element);
		}

		return _visuals[slot];
	}

	// The peers of the rows on screen form a tree like the rows: a row nests under the nearest row above it with a smaller depth, so a screen reader
	// derives the level of a row from its place in the tree. A row whose parent is not on screen stands directly under the list.
	private bool UpdateNesting(IReadOnlyList<TreeListRow> rows)
	{
		List<TreeListRowElement> elements = [.. _visuals.Take(rows.Count)];
		int[] parents = TreeListNestingCalculator.GetParents([.. rows.Select(row => row.Depth)]);

		var nested = new List<TreeListRowElement>?[elements.Count];
		List<TreeListRowElement> topLevel = [];

		for (int index = 0; index < elements.Count; index++)
		{
			if (parents[index] < 0)
				topLevel.Add(elements[index]);
			else
				(nested[parents[index]] ??= []).Add(elements[index]);
		}

		for (int index = 0; index < elements.Count; index++)
		{
			TreeListRowElement? parent = parents[index] < 0 ? null : elements[parents[index]];

			if (elements[index].Placement.Set(parent, nested[index] ?? []))
				TreeListSeam.InvalidateAutomationChildren(elements[index]);
		}

		foreach (TreeListRowElement visual in _visuals.Skip(rows.Count))
			_ = visual.Placement.Set(parent: null, rows: []);

		bool isChanged = !topLevel.SequenceEqual(_topLevelRows);

		_topLevelRows = topLevel;
		return isChanged;
	}

	private void UpdateDropOverlay(TreeListViewLayout layout, double height)
	{
		DropState state = _coordinator?.State ?? DropState.Idle;
		_drop?.Update(state, layout, offset: ScrollOffset, height, pointerX: _pointerX, pointerY: _pointerY);
	}

	private void EnsureVisible(int rowIndex)
	{
		double rowHeight = RowHeight;
		double height = CanvasPart is null ? 0.0 : TreeListSeam.GetHeight(CanvasPart);
		double top = rowIndex * rowHeight;

		if (top < ScrollOffset)
			ScrollOffset = top;
		else if (top + rowHeight > ScrollOffset + height)
			ScrollOffset = top + rowHeight - height;
	}

	private void FocusList() => TreeListSeam.FocusElement(this);

	// Refreshes the list when the key of the triangle or the font size of the list changes, because the place of the triangle depends on both.
	private partial void TrackExpanderFontSize();

	private void HandleStateChanged(object? sender, EventArgs e)
	{
		// A filter that a host sets or clears after the request answers another command, so the box that opens with the template keeps no focus.
		if (_isFilterFocusPending && Controller.FilterText != _pendingFilterText)
			_isFilterFocusPending = false;

		Refresh();
	}

	private void HandleDragStateChanged(object? sender, EventArgs e) => Refresh();

	// Only a request to type a filter moves the focus; a filter that a host sets through SetFilterText never does.
	private void HandleFilterInputRequested(object? sender, EventArgs e)
	{
		if (!IsFilterBoxEnabled)
			return;

		// A request that arrives before the template is applied waits for the box, which opens with the template.
		if (_filter is null)
		{
			_isFilterFocusPending = true;
			_pendingFilterText = Controller.FilterText;
		}
		else
			_filter.Focus();
	}

	private void HandleFocusChanged(bool hasFocus)
	{
		_hasFocus = hasFocus;
		Refresh();
	}

	private void HandleScrolled(double value)
	{
		if (_isUpdatingScrollBar)
			return;

		ScrollOffset = value;
		Refresh();
	}

	internal void HandleWheel(int rows)
	{
		ScrollOffset = Math.Clamp(ScrollOffset + (rows * WheelRows * RowHeight), 0.0, _maxOffset);
		Refresh();
	}

	// The row under a point is the row that the view drew there, found again by its key, because the controller can hold back the publish of rows that
	// loads changed above it and the click must act on the row the user saw.
	private int RowAt(double y)
	{
		double position = y + ScrollOffset;

		if (position < 0.0)
			return -1;

		int row = (int)(position / RowHeight);

		// A point in the window that the last draw asked for, but past the rows it got, is empty space, whatever the live list holds there now.
		if (row >= _drawnFirstRow + _drawnRows.Count && row < _drawnFirstRow + _drawnWindow)
			return -1;

		if (row < _drawnFirstRow || row >= _drawnFirstRow + _drawnRows.Count)
			return row < Controller.RowCount ? row : -1;

		TreeListRow drawn = _drawnRows[row - _drawnFirstRow];

		if (drawn.Kind == TreeListRowKind.Item && drawn.Key is { } key)
			return Controller.FindRowIndex(key);

		return FindSyntheticRow(drawn);
	}

	// A loading, error or placeholder row has the key of its parent and is the first row below it, so it is found by the parent. A row that
	// cannot be found moved away with its parent, which a press leaves alone, because it is no row that the user can act on.
	private int FindSyntheticRow(TreeListRow drawn)
	{
		int parent = drawn.Key is { } parentKey ? Controller.FindRowIndex(parentKey) : -1;

		if (drawn.Key is not null && parent < 0)
			return MovedRow;

		int candidate = parent + 1;

		bool isSame = candidate < Controller.RowCount && Controller.GetRows(candidate, 1) is [{ } live] && live.Kind == drawn.Kind && Equals(live.Key, drawn.Key);

		return isSame ? candidate : MovedRow;
	}

	private TreeListViewLayout CurrentLayout(TreeListRowElement? row) =>
		new(
			RowHeight: RowHeight,
			IndentWidth: IndentWidth,
			Width: CanvasPart is null ? 0.0 : TreeListSeam.GetWidth(CanvasPart),
			ExpanderWidth: _expanderWidth,
			RowInset: ResolveRowInset(row)
		);

	private TreeListRowElement? ElementOfRow(int rowIndex) => rowIndex < 0 ? null : _visuals.Find(visual => visual.RowIndex == rowIndex);

	// The border of a row shifts its parts right, and a style can give one state of a row another border, so the places that line up with a label
	// read the border of the row they work on. A row that is not realized takes the border of the first realized row, and the default without one.
	private double ResolveRowInset(TreeListRowElement? row) =>
		(row ?? _visuals.Find(visual => visual.RowIndex >= 0))?.BorderThickness.Left ?? TreeListRowElement.DefaultRowInset;

	// The place of the chevron is as wide as the size that a key of the host sets, or else the font size of the list, and never less than 16, so a
	// large size does not clip a large geometry and the hit area, the drop line and the rename box move with the place.
	private void ResolveExpander()
	{
		double fontSize = TreeListSeam.TryGetExpanderFontSize(this, out double size) ? size : FontSize;

		_expanderWidth = Math.Max(TreeListRowElement.ExpanderWidth, Math.Ceiling(fontSize));
	}

	internal bool HandleKey(TreeListKeyInput input)
	{
		if (IsRenameOpen)
			return false;

		// The filter box keeps its own keys; the keys that move through the rows it filters still reach the list.
		if (
			_filter is { HasFocus: true }
			&& input.Key
				is not (TreeListKeyKind.Up or TreeListKeyKind.Down or TreeListKeyKind.PageUp or TreeListKeyKind.PageDown or TreeListKeyKind.Filter)
		)
		{
			return false;
		}

		// A host that filters from its own box turned the filter box off, so the key leaves the list to the host.
		if (input.Key is TreeListKeyKind.Filter && !IsFilterBoxEnabled)
			return false;

		if (input.Text is { Length: > 0 } text)
			return Controller.HandleTextInput(text);

		return input.Key is { } key && Controller.HandleKey(key, input.Modifiers, Math.Max(1, VisibleRowCount - 1));
	}

	internal void HandlePressed(TreeListPointerInput input)
	{
		if (_rename?.Contains(input.X, input.Y) == true)
			return;

		if (!input.IsPrimary)
		{
			SelectForContextMenu(input.Y);
			return;
		}

		// The row is found before the list takes the focus, because the focus redraws the list from the live rows.
		int row = RowAt(input.Y);

		FocusList();

		if (row == MovedRow)
			return;

		if (row < 0)
		{
			Controller.ClearSelection();
			return;
		}

		TreeListRow info = Controller.GetRows(row, 1)[0];

		if (input.ClickCount >= 2 && !IsOnExpander(input.X, info))
		{
			Controller.ActivateRow(row);
			return;
		}

		if (info.IsExpandable && IsOnExpander(input.X, info))
		{
			Controller.ToggleRow(row);
			return;
		}

		_pressedRow = row;
		_pressX = input.X;
		_pressY = input.Y;
		_triggerEvent = input.Source;

		if (CanvasPart is not null)
			TreeListSeam.CapturePointer(CanvasPart, input.Source);

		if (_coordinator is not null)
			_coordinator.HandlePress(row, input.Modifiers);
		else
			_ = Controller.BeginPress(row, input.Modifiers);
	}

	// A press of another button selects the row under it unless the row is selected already, so a context menu acts on the row it opened over.
	private void SelectForContextMenu(double y)
	{
		int row = RowAt(y);

		FocusList();

		if (row >= 0 && !Controller.GetRows(row, 1)[0].IsSelected)
			Controller.SelectRow(row, InputModifiers.None);
	}

	private bool IsOnExpander(double x, TreeListRow row)
	{
		double left = row.Depth * IndentWidth;
		return x >= left && x < left + _expanderWidth;
	}

	internal void HandleMoved(TreeListPointerInput input)
	{
		if (_isDisposed || _pressedRow < 0 || _isDragging || !input.IsPrimary || _coordinator is null || CanvasPart is not { } canvas)
			return;

		(double thresholdX, double thresholdY) = TreeListSeam.GetDragThreshold();

		if (Math.Abs(input.X - _pressX) < thresholdX && Math.Abs(input.Y - _pressY) < thresholdY)
			return;

		SystemDragRequest? request = _coordinator.StartDrag();
		object? source = _triggerEvent;

		_pressedRow = -1;

		TreeListSeam.ReleasePointer(canvas, source);

		if (request is not null)
			_ = RunDragAsync(request, source, canvas);
	}

	private async Task RunDragAsync(SystemDragRequest request, object? triggerEvent, Canvas canvas)
	{
		TransferEffects effect = TransferEffects.None;

		_isDragging = true;

		try
		{
			ShowPreview(request);
			effect = await _startDragAsync(canvas, triggerEvent, request).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_reportFault?.Invoke(exception);
		}
		finally
		{
			_isDragging = false;
			_preview.Close();
			_coordinator?.HandleDragFinished(effect);

			// A release that the tree refuses delivers no leave and no drop, so the hover of this tree ends with the drag.
			EndHover();
		}
	}

	// A preview that cannot be shown costs the drag its picture and nothing else.
	private void ShowPreview(SystemDragRequest request)
	{
		try
		{
			_preview.Show(owner: this, new DragPreviewModel(request.Session.Items, request.Label));
		}
		catch (Exception exception)
		{
			_reportFault?.Invoke(exception);
		}
	}

	internal void HandleReleased(TreeListPointerInput input)
	{
		if (_pressedRow < 0 || !input.IsPrimary)
			return;

		int row = _pressedRow;

		_pressedRow = -1;

		if (CanvasPart is not null)
			TreeListSeam.ReleasePointer(CanvasPart, _triggerEvent);

		if (_coordinator is not null)
			_coordinator.HandleRelease(row, input.Modifiers);
		else
			Controller.CompletePress(row, input.Modifiers);
	}

	private void HandleCaptureLost()
	{
		if (_pressedRow < 0 || _isDragging)
			return;

		_pressedRow = -1;
		Controller.CancelPress();
	}

	internal TransferEffects HandleDragOver(DropInput input)
	{
		if (_isDisposed || _coordinator is null)
			return TransferEffects.None;

		// A leave that was posted before this input is a hand-over from one child of the tree to the next, not the end of the hover.
		_dragEpoch++;

		_pointerX = input.X;
		_pointerY = input.Y;
		_tick ??= TreeListSeam.StartTimer(TimeSpan.FromMilliseconds(50.0), HandleTick);

		DragPayload payload = _coordinator.Hub.ReadPayload(input.DescriptorText, input.FilePaths, input.Text);

		TransferEffects effect = _coordinator.HandleDragOver(
			payload,
			hit: HitAt(input.X, input.Y),
			modifiers: input.Modifiers,
			allowedEffects: input.AllowedEffects,
			pointerY: input.Y,
			viewportHeight: CanvasPart is null ? 0.0 : TreeListSeam.GetHeight(CanvasPart)
		);

		Refresh();
		return effect;
	}

	// The system tells a leave for each child of the tree that the pointer leaves, and the enter of the next child follows it. A check after the
	// pending input ends the hover only when no over or drop reached the view in between.
	internal void HandleDragLeave()
	{
		int epoch = _dragEpoch;

		TreeListSeam.Post(
			this,

			() =>
			{
				if (_dragEpoch == epoch)
					EndHover();
			}
		);
	}

	private void EndHover()
	{
		if (_isDisposed)
			return;

		_dragEpoch++;

		StopTick();
		_coordinator?.HandleDragLeave();
		Refresh();
	}

	internal TransferEffects HandleDrop(DropInput input)
	{
		if (_isDisposed || _coordinator is null)
			return TransferEffects.None;

		_dragEpoch++;

		StopTick();

		DragPayload payload = _coordinator.Hub.ReadPayload(input.DescriptorText, input.FilePaths, input.Text);

		DropResult result = _coordinator.HandleDrop(
			payload,
			hit: HitAt(input.X, input.Y),
			modifiers: input.Modifiers,
			allowedEffects: input.AllowedEffects,
			pointerY: input.Y
		);

		_ = ObserveAsync(result.Completion);
		Refresh();

		return result.Effect;
	}

	private async Task ObserveAsync(Task<TransferResult> completion)
	{
		try
		{
			_ = await completion.ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_reportFault?.Invoke(exception);
		}
	}

	internal DropHit HitAt(double x, double y)
	{
		int row = RowAt(y);

		if (row < 0)
			return DropHit.None;

		double rowHeight = RowHeight;
		double indentWidth = IndentWidth;

		double fraction = (y + ScrollOffset) % rowHeight / rowHeight;
		TreeListRow info = Controller.GetRows(row, 1)[0];
		TreeListRowElement? visual = _visuals.Find(candidate => candidate.Row is { } shown && shown.Kind == info.Kind && Equals(shown.Key, info.Key));

		// The level is the indent column the pointer is in, so a pointer left of the row's own label asks for a shallower drop.
		int level = indentWidth > 0.0 ? Math.Max(0, (int)(x / indentWidth)) : -1;

		return new DropHit(
			ItemIndex: row,
			fraction,
			Offset: x,
			SegmentIndex: visual?.GetSegmentAt(x, info, CurrentLayout(visual)) ?? -1,
			PointerLevel: level
		);
	}

	private void HandleTick()
	{
		if (_coordinator is null)
			return;

		_coordinator.Tick();
		double step = _coordinator.State.AutoScrollStep;

		if (step != 0.0)
		{
			ScrollOffset = Math.Clamp(ScrollOffset + step, 0.0, _maxOffset);
			Refresh();
		}
	}

	private void StopTick()
	{
		_tick?.Dispose();
		_tick = null;
	}
}
