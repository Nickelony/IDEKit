#if AVALONIATREELIST
using Avalonia.Controls;
#else
using System.Windows.Controls;
#endif // AVALONIATREELIST

#if AVALONIATREELIST

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif
/// <summary>The filter box of a list: a text box in the top right corner whose text keeps the rows that contain it.</summary>
/// <remarks>
/// The box is a part of the template of the view, so the overlay positions and fills it and leaves its look to the theme.
/// </remarks>
internal sealed class TreeListFilterOverlay
{
	private const double MaxBoxWidth = 220.0;
	private const double MinBoxWidth = 80.0;
	private const double Margin = 8.0;

	private readonly ITreeListController _controller;
	private readonly Action _focusList;
	private readonly Action<bool> _noMatchesChanged;
	private readonly TextBox _box;

	private bool _isOpen;
	private bool _isUpdating;
	private bool _isComposing;

	private double _boxLeft;
	private double _boxTop;

	internal TreeListFilterOverlay(TextBox box, ITreeListController controller, Action focusList, Action<bool> noMatchesChanged)
	{
		_box = box;
		_controller = controller;
		_focusList = focusList;
		_noMatchesChanged = noMatchesChanged;

		TreeListSeam.SetVisible(_box, false);
		TreeListSeam.SetZIndex(_box, 20);
		TreeListSeam.SetAccessibleName(_box, "Filter");

		TreeListSeam.AttachEditBox(box: _box, changed: HandleTextChanged, key: HandleKey, lostFocus: () => { }, compositionChanged: HandleCompositionChanged);
	}

	/// <summary>Whether the box is shown.</summary>
	internal bool IsOpen => _isOpen;

	/// <summary>Whether the box holds the keyboard focus, so its keys belong to it.</summary>
	internal bool HasFocus => _isOpen && _box.IsKeyboardFocusWithin;

	/// <summary>The text box, which a test types into.</summary>
	internal TextBox FilterBox => _box;

	/// <summary>Tells whether a point of the list is inside the open box, so a press on the box does not count as a press on the list.</summary>
	internal bool Contains(double x, double y) =>
		_isOpen && x >= _boxLeft && x <= _boxLeft + _box.Width && y >= _boxTop && y <= _boxTop + _box.Height;

	internal void Update(string? text, int rowCount, TreeListViewLayout layout)
	{
		if (text is null)
		{
			Close();
			return;
		}

		bool opening = !_isOpen;

		_isUpdating = true;

		try
		{
			double width = Math.Min(MaxBoxWidth, Math.Max(MinBoxWidth, layout.Width - (2.0 * Margin)));

			_box.Width = width;
			_box.Height = layout.RowHeight;

			_boxLeft = Math.Max(0.0, layout.Width - width - Margin);
			_boxTop = Margin / 2.0;

			Canvas.SetLeft(_box, _boxLeft);
			Canvas.SetTop(_box, _boxTop);
			TreeListSeam.SetVisible(_box, true);

			_noMatchesChanged(text.Length > 0 && rowCount == 0);

			if (opening)
			{
				_isOpen = true;
				_box.Text = text;
				TreeListSeam.SelectRange(_box, 0, text.Length);
			}
			else if (!_isComposing && (_box.Text ?? string.Empty) != text)
			{
				_box.Text = text;
			}
		}
		finally
		{
			_isUpdating = false;
		}

		if (opening)
		{
			TreeListSeam.FocusElement(_box);
			TreeListSeam.FocusElementLater(_box, () => _isOpen);
		}
	}

	internal void Close()
	{
		if (!_isOpen)
			return;

		_isOpen = false;
		_isComposing = false;

		TreeListSeam.SetVisible(_box, false);
		_noMatchesChanged(false);
	}

	private void HandleTextChanged(string text)
	{
		if (!_isUpdating && _isOpen && !_isComposing)
			_controller.SetFilterText(text);
	}

	/// <summary>Tells the box that a composition of an input method editor began or ended; the filter follows the finished text.</summary>
	internal void HandleCompositionChanged(bool isComposing)
	{
		if (_isComposing == isComposing)
			return;

		_isComposing = isComposing;

		if (!isComposing && _isOpen && !_isUpdating)
			_controller.SetFilterText(_box.Text ?? string.Empty);
	}

	/// <summary>Reacts to a key of the box.</summary>
	/// <returns>
	/// <see langword="false"/> while a composition runs, because the input method editor owns the key then; otherwise, <see langword="true"/>.
	/// </returns>
	internal bool HandleKey(TreeListEditBoxKind key)
	{
		if (_isComposing)
			return false;

		switch (key)
		{
			case TreeListEditBoxKind.Escape:
				_controller.ClearFilter();
				_focusList();
				break;

			case TreeListEditBoxKind.Enter:
				_focusList();
				break;
		}

		return true;
	}
}
