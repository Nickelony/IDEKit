#if AVALONIATREELIST
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIATREELIST

#if AVALONIATREELIST

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>
/// Shows the rows of a tree list controller as a virtualized list with an expander, an inline rename box, selection, keys, and drag and drop
/// within the tree, between trees and windows, and with the operating system.
/// </summary>
/// <remarks>
/// <para>
/// The view draws only the rows of its viewport, a few elements reused for whichever rows are on screen, so a tree of a million rows costs
/// the same as one of a hundred. Every row has the same height. The view reads <see cref="ITreeListController.GetRows"/> whenever the controller
/// raises its state change and reports the clicks, keys and drags of the user back to the controller and to the drag coordinator,
/// which hold all the meaning.
/// </para>
/// <para>
/// The view must be created and used on the thread of its toolkit. Disposing it detaches it from the controller and the coordinator;
/// it does not dispose them. The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md">guide</see> describes the keys
/// and the drag and drop.
/// </para>
/// </remarks>
public sealed class TreeListView : Border, IDisposable
{
	private const double DefaultRowHeight = 22.0;
	private const double DefaultIndentWidth = 16.0;
	private const double WheelRows = 3.0;

	private readonly ITreeListController _controller;
	private readonly ITreeListDragCoordinator? _coordinator;
	private readonly Action<Exception>? _reportFault;
	private readonly Func<Element, object?, TreeListDragRequest, Task<TransferEffects>> _startDrag;
	private readonly Canvas _canvas = new();
	private readonly ScrollBar _scrollBar;
	private readonly List<TreeListRowVisual> _visuals = [];
	private readonly TreeListRenameOverlay _rename;
	private readonly TreeListFilterOverlay _filter;
	private readonly TreeListDropOverlay _drop;
	private readonly TreeListDragPreview _preview = new();

	private TreeListTheme _theme = TreeListTheme.Light;
	private Func<string?, string?>? _iconGlyphs;

	private double _rowHeight = DefaultRowHeight;
	private double _indentWidth = DefaultIndentWidth;
	private double _offset;
	private double _maxOffset;

	private bool _hasFocus;
	private bool _isUpdatingScrollBar;
	private bool _isDisposed;

	private int _lastFocusIndex = -1;
	private int _lastBoundRowCount = -1;

	private List<TreeListRowElement> _topLevelRows = [];

	private int _pressedRow = -1;

	private double _pressX;
	private double _pressY;

	private object? _pressSource;
	private bool _isDragging;

	private double _pointerX;
	private double _pointerY;

	private IDisposable? _tick;

	/// <summary>Creates a view over a controller.</summary>
	/// <param name="controller">The controller whose rows the view shows.</param>
	/// <param name="dragCoordinator">
	/// The coordinator of the drags out of and into the tree, or <see langword="null"/> for a tree with no drag and drop.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure the view contained, such as a commit of the rename box or a drop that threw. It runs on the thread of the view
	/// and must not throw. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="controller"/> is <see langword="null"/>.</exception>
	public TreeListView(ITreeListController controller, ITreeListDragCoordinator? dragCoordinator = null, Action<Exception>? reportFault = null)
		: this(controller, dragCoordinator, reportFault, startDrag: TreeListSeam.StartDragAsync) { }

	// The drag of the operating system is a modal loop, so a test replaces it with a collaborator that plays the part of the system.
	internal TreeListView(
		ITreeListController controller,
		ITreeListDragCoordinator? dragCoordinator,
		Action<Exception>? reportFault,
		Func<Element, object?, TreeListDragRequest, Task<TransferEffects>> startDrag
	)
	{
		ArgumentNullException.ThrowIfNull(controller);
		ArgumentNullException.ThrowIfNull(startDrag);

		_startDrag = startDrag;
		_controller = controller;
		_coordinator = dragCoordinator;
		_reportFault = reportFault;
		_scrollBar = TreeListSeam.CreateScrollBar(HandleScrolled);
		_rename = new TreeListRenameOverlay(canvas: _canvas, controller, FocusList, reportFault);
		_filter = new TreeListFilterOverlay(_canvas, controller, FocusList);
		_drop = new TreeListDropOverlay(_canvas);

		DockPanel panel = new();

		DockPanel.SetDock(_scrollBar, Dock.Right);

		panel.Children.Add(_scrollBar);
		panel.Children.Add(_canvas);

		Child = panel;
		_canvas.ClipToBounds = true;
		_canvas.Background = Brushes.Transparent;

		TreeListSeam.SetFocusable(this);
		TreeListSeam.SetAccessibleName(this, "Tree list");

		TreeListSeam.AttachInput(
			this,
			_canvas,

			new TreeListInputHooks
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
			}
		);

		TreeListSeam.AttachFocus(this, HandleFocusChanged);
		TreeListSeam.AttachSizeChanged(_canvas, Refresh);

		_controller.StateChanged += HandleStateChanged;

		if (_coordinator is not null)
			_coordinator.StateChanged += HandleDragStateChanged;

		Refresh();
	}

	/// <summary>The brushes of the view.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public TreeListTheme ViewTheme
	{
		get => _theme;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			_theme = value;
			Refresh();
		}
	}

	/// <summary>
	/// Maps the icon key of a row to the text that the view draws as its icon, such as an emoji or a glyph of an icon font,
	/// or <see langword="null"/> to draw no icon. A host that wants images draws its own rows.
	/// </summary>
	public Func<string?, string?>? IconGlyphs
	{
		get => _iconGlyphs;
		set
		{
			_iconGlyphs = value;
			Refresh();
		}
	}

	/// <summary>The height of every row.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	public double RowHeight
	{
		get => _rowHeight;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);

			_rowHeight = value;
			Refresh();
		}
	}

	/// <summary>The indent of each level of the tree.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	public double IndentWidth
	{
		get => _indentWidth;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);

			_indentWidth = value;
			Refresh();
		}
	}

	/// <summary>The index of the first row that is at least partly in the viewport.</summary>
	public int FirstVisibleRow => (int)(_offset / _rowHeight);

	/// <summary>The number of rows the viewport holds, counting a row that is cut off at the bottom.</summary>
	public int VisibleRowCount => (int)Math.Ceiling(TreeListSeam.GetHeight(_canvas) / _rowHeight);

	/// <summary>The number of row elements in use, which stays near the height of the viewport however long the list is.</summary>
	internal int RealizedRowCount => _visuals.Count(visual => visual.RowIndex >= 0);

	/// <summary>Whether the inline rename box is open.</summary>
	internal bool IsRenameOpen => _rename.IsOpen;

	/// <summary>The inline rename box, which a test types into.</summary>
	internal TreeListRenameOverlay RenameBox => _rename;

	/// <summary>The filter box, which a test types into.</summary>
	internal TreeListFilterOverlay FilterBox => _filter;

	/// <summary>The controller whose rows the view shows, which the automation peers act through.</summary>
	internal ITreeListController Controller => _controller;

	/// <summary>
	/// What assistive technology reads directly inside the list: the rows on screen that nest under no other row on screen, then the scroll bar
	/// and the boxes that are open.
	/// </summary>
	/// <remarks>
	/// The other rows nest under those, as <see cref="TreeListRowPlacement.Rows"/> says. The visual tree also holds the spare row elements
	/// and the closed boxes, which assistive technology has no use for.
	/// </remarks>
	internal IEnumerable<Element> AutomationChildren
	{
		get
		{
			foreach (TreeListRowElement row in _topLevelRows)
				yield return row;

			if (_maxOffset > 0.0)
				yield return _scrollBar;

			if (_rename.IsOpen)
				yield return _rename.EditBox;

			if (_filter.IsOpen)
				yield return _filter.FilterBox;
		}
	}

	/// <summary>The row elements that show a row now, in the order of their slots.</summary>
	internal IEnumerable<TreeListRowElement> RealizedRows => _visuals.Where(visual => visual.RowIndex >= 0).Select(visual => visual.Element);

	/// <summary>The offset of the viewport from the top of the list.</summary>
	internal double ScrollOffset => _offset;

	/// <summary>Scrolls the list so that a row is in the viewport.</summary>
	/// <param name="rowIndex">The index of the row.</param>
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

		_isDisposed = true;
		_controller.StateChanged -= HandleStateChanged;

		if (_coordinator is not null)
			_coordinator.StateChanged -= HandleDragStateChanged;

		_tick?.Dispose();
		_preview.Close();
	}

	internal void Refresh()
	{
		if (_isDisposed)
			return;

		double height = TreeListSeam.GetHeight(_canvas);
		double width = TreeListSeam.GetWidth(_canvas);

		int focus = _controller.FocusIndex;

		_maxOffset = Math.Max(0.0, (_controller.RowCount * _rowHeight) - height);

		if (focus != _lastFocusIndex && focus >= 0 && !_isDragging && height > 0.0)
			EnsureVisible(focus);

		_lastFocusIndex = focus;
		_offset = Math.Clamp(_offset, 0.0, _maxOffset);

		Background = _theme.Background;

		_isUpdatingScrollBar = true;
		TreeListSeam.SetScrollBar(bar: _scrollBar, maximum: _maxOffset, viewport: height, value: _offset);
		TreeListSeam.SetVisible(_scrollBar, _maxOffset > 0.0);
		_isUpdatingScrollBar = false;

		TreeListViewLayout layout = new(_rowHeight, _indentWidth, width);
		IReadOnlyList<TreeListRow> rows = _controller.GetRows(FirstVisibleRow, (int)Math.Ceiling(height / _rowHeight) + 1);

		for (int index = 0; index < rows.Count; index++)
		{
			TreeListRowVisual visual = GetVisual(index);
			TreeListRow row = rows[index];

			visual.Bind(row, layout, theme: _theme, listHasFocus: _hasFocus, iconGlyph: _iconGlyphs?.Invoke(row.Descriptor.IconKey) ?? string.Empty);
			Canvas.SetLeft(visual.Element, 0.0);
			Canvas.SetTop(visual.Element, (row.Index * _rowHeight) - _offset);
			TreeListSeam.SetVisible(visual.Element, true);
		}

		for (int index = rows.Count; index < _visuals.Count; index++)
		{
			TreeListSeam.SetVisible(_visuals[index].Element, false);
			_visuals[index].Clear();
		}

		bool isTopLevelChanged = UpdateNesting(rows);

		if (rows.Count != _lastBoundRowCount || isTopLevelChanged)
		{
			_lastBoundRowCount = rows.Count;
			TreeListSeam.InvalidateAutomationChildren(this);
		}

		_rename.Update(state: _controller.Edit, layout, offset: _offset, theme: _theme);
		_filter.Update(text: _controller.FilterText, rowCount: _controller.RowCount, layout, theme: _theme);

		UpdateDropOverlay(layout, height);
	}

	private TreeListRowVisual GetVisual(int slot)
	{
		while (_visuals.Count <= slot)
		{
			TreeListRowVisual visual = new(this);

			_visuals.Add(visual);
			_canvas.Children.Add(visual.Element);
		}

		return _visuals[slot];
	}

	// The peers of the rows on screen form a tree like the rows: a row nests under the nearest row above it with a smaller depth, so a screen reader
	// derives the level of a row from its place in the tree. A row whose parent is not on screen stands directly under the list.
	private bool UpdateNesting(IReadOnlyList<TreeListRow> rows)
	{
		List<TreeListRowElement> elements = [.. _visuals.Take(rows.Count).Select(visual => visual.Element)];
		int[] parents = TreeListNestingCalculator.GetParents([.. rows.Select(row => row.Depth)]);
		List<TreeListRowElement>?[] nested = new List<TreeListRowElement>?[elements.Count];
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

		foreach (TreeListRowVisual visual in _visuals.Skip(rows.Count))
			_ = visual.Element.Placement.Set(parent: null, rows: []);

		bool isChanged = !topLevel.SequenceEqual(_topLevelRows);

		_topLevelRows = topLevel;
		return isChanged;
	}

	private void UpdateDropOverlay(TreeListViewLayout layout, double height)
	{
		TreeListDragState state = _coordinator?.State ?? TreeListDragState.Idle;
		_drop.Update(state, layout, offset: _offset, height, pointerX: _pointerX, pointerY: _pointerY, theme: _theme);
	}

	private void EnsureVisible(int rowIndex)
	{
		double height = TreeListSeam.GetHeight(_canvas);
		double top = rowIndex * _rowHeight;

		if (top < _offset)
			_offset = top;
		else if (top + _rowHeight > _offset + height)
			_offset = top + _rowHeight - height;
	}

	private void FocusList() => TreeListSeam.FocusElement(this);

	private void HandleStateChanged(object? sender, EventArgs e) => Refresh();

	private void HandleDragStateChanged(object? sender, EventArgs e) => Refresh();

	private void HandleFocusChanged(bool hasFocus)
	{
		_hasFocus = hasFocus;
		Refresh();
	}

	private void HandleScrolled(double value)
	{
		if (_isUpdatingScrollBar)
			return;

		_offset = value;
		Refresh();
	}

	internal void HandleWheel(int rows)
	{
		_offset = Math.Clamp(_offset + (rows * WheelRows * _rowHeight), 0.0, _maxOffset);
		Refresh();
	}

	private int RowAt(double y)
	{
		double position = y + _offset;

		if (position < 0.0)
			return -1;

		int row = (int)(position / _rowHeight);
		return row < _controller.RowCount ? row : -1;
	}

	private TreeListViewLayout CurrentLayout() => new(_rowHeight, _indentWidth, TreeListSeam.GetWidth(_canvas));

	internal bool HandleKey(TreeListKeyInput input)
	{
		if (_rename.IsOpen)
			return false;

		// The filter box keeps its own keys; the keys that move through the rows it filters still reach the list.
		if (_filter.HasFocus && input.Key is not (TreeListKeyKind.Up or TreeListKeyKind.Down or TreeListKeyKind.PageUp or TreeListKeyKind.PageDown or TreeListKeyKind.Filter))
			return false;

		if (input.Text is { Length: > 0 } text)
			return _controller.HandleTextInput(text);

		return input.Key is { } key && _controller.HandleKey(key, input.Modifiers, Math.Max(1, VisibleRowCount - 1));
	}

	internal void HandlePressed(TreeListPointerInput input)
	{
		if (_rename.Contains(input.X, input.Y) || _filter.Contains(input.X, input.Y))
			return;

		if (!input.IsPrimary)
		{
			SelectForContextMenu(input.Y);
			return;
		}

		FocusList();
		int row = RowAt(input.Y);

		if (row < 0)
		{
			_controller.ClearSelection();
			return;
		}

		TreeListRow info = _controller.GetRows(row, 1)[0];

		if (input.ClickCount >= 2 && !IsOnExpander(input.X, info))
		{
			_controller.ActivateRow(row);
			return;
		}

		if (info.IsExpandable && IsOnExpander(input.X, info))
		{
			_controller.ToggleRow(row);
			return;
		}

		_pressedRow = row;
		_pressX = input.X;
		_pressY = input.Y;
		_pressSource = input.Source;

		TreeListSeam.CapturePointer(_canvas, input.Source);

		if (_coordinator is not null)
			_coordinator.HandlePress(row, input.Modifiers);
		else
			_ = _controller.BeginPress(row, input.Modifiers);
	}

	// A press of another button selects the row under it unless the row is selected already, so a context menu acts on the row it opened over.
	private void SelectForContextMenu(double y)
	{
		FocusList();
		int row = RowAt(y);

		if (row >= 0 && !_controller.GetRows(row, 1)[0].IsSelected)
			_controller.SelectRow(row, InputModifiers.None);
	}

	private bool IsOnExpander(double x, TreeListRow row)
	{
		double left = row.Depth * _indentWidth;
		return x >= left && x < left + TreeListRowVisual.ExpanderWidth;
	}

	internal void HandleMoved(TreeListPointerInput input)
	{
		if (_pressedRow < 0 || _isDragging || !input.IsPrimary || _coordinator is null)
			return;

		(double thresholdX, double thresholdY) = TreeListSeam.GetDragThreshold();

		if (Math.Abs(input.X - _pressX) < thresholdX && Math.Abs(input.Y - _pressY) < thresholdY)
			return;

		TreeListDragRequest? request = _coordinator.StartDrag();
		object? source = _pressSource;

		_pressedRow = -1;
		TreeListSeam.ReleasePointer(_canvas, source);

		if (request is not null)
			_ = RunDragAsync(request, source);
	}

	private async Task RunDragAsync(TreeListDragRequest request, object? pressSource)
	{
		TransferEffects effect = TransferEffects.None;

		_isDragging = true;

		try
		{
			ShowPreview(request.Label);
			effect = await _startDrag(_canvas, pressSource, request).ConfigureAwait(true);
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
			Refresh();
		}
	}

	// A preview that cannot be shown costs the drag its picture and nothing else.
	private void ShowPreview(string label)
	{
		try
		{
			_preview.Show(this, label, _theme);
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
		TreeListSeam.ReleasePointer(_canvas, _pressSource);

		if (_coordinator is not null)
			_coordinator.HandleRelease(row, input.Modifiers);
		else
			_controller.CompletePress(row, input.Modifiers);
	}

	private void HandleCaptureLost()
	{
		if (_pressedRow < 0 || _isDragging)
			return;

		_pressedRow = -1;
		_controller.CancelPress();
	}

	internal TransferEffects HandleDragOver(TreeListDropInput input)
	{
		if (_coordinator is null)
			return TransferEffects.None;

		_pointerX = input.X;
		_pointerY = input.Y;
		_tick ??= TreeListSeam.StartTimer(TimeSpan.FromMilliseconds(50.0), HandleTick);

		TreeListDragPayload payload = _coordinator.Hub.ReadPayload(input.DescriptorText, input.Files, input.Text);

		TransferEffects effect = _coordinator.HandleDragOver(
			payload,
			hit: HitAt(input.X, input.Y),
			modifiers: input.Modifiers,
			allowedEffects: input.AllowedEffects,
			pointerY: input.Y,
			viewportHeight: TreeListSeam.GetHeight(_canvas)
		);

		Refresh();
		return effect;
	}

	internal void HandleDragLeave()
	{
		StopTick();
		_coordinator?.HandleDragLeave();
		Refresh();
	}

	internal TransferEffects HandleDrop(TreeListDropInput input)
	{
		if (_coordinator is null)
			return TransferEffects.None;

		StopTick();

		TreeListDragPayload payload = _coordinator.Hub.ReadPayload(input.DescriptorText, input.Files, input.Text);
		TreeListDropResult result = _coordinator.HandleDrop(payload, hit: HitAt(input.X, input.Y), modifiers: input.Modifiers, allowedEffects: input.AllowedEffects);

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

	private TreeListHit HitAt(double x, double y)
	{
		int row = RowAt(y);

		if (row < 0)
			return TreeListHit.None;

		double fraction = ((y + _offset) % _rowHeight) / _rowHeight;
		TreeListRow info = _controller.GetRows(row, 1)[0];
		TreeListRowVisual? visual = _visuals.Find(candidate => candidate.RowIndex == row);

		// The level is the indent column the pointer is in, so a pointer left of the row's own label asks for a shallower drop.
		int level = _indentWidth > 0.0 ? Math.Max(0, (int)(x / _indentWidth)) : -1;

		return new TreeListHit(RowIndex: row, YFraction: fraction, XOffset: x, SegmentIndex: visual?.GetSegmentAt(x, info, CurrentLayout()) ?? -1, PointerLevel: level);
	}

	private void HandleTick()
	{
		if (_coordinator is null)
			return;

		_coordinator.Tick();
		double step = _coordinator.State.AutoScrollStep;

		if (step != 0.0)
		{
			_offset = Math.Clamp(_offset + step, 0.0, _maxOffset);
			Refresh();
		}
	}

	private void StopTick()
	{
		_tick?.Dispose();
		_tick = null;
	}
}
