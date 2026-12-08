#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA
/// <summary>
/// The filter box of a list: a text box in a band above the rows whose text keeps the rows that contain it.
/// </summary>
/// <remarks>
/// The box is a part of the template of the view, which docks it above the canvas of the rows, so an open box takes
/// a band of its own and the rows start below it. The overlay sizes and fills it and leaves its look to the theme.
/// </remarks>
internal sealed class TreeListFilterOverlay
{
	private const double MaxBoxWidth = 220.0;
	private const double MinBoxWidth = 80.0;
	private const double Margin = 8.0;

	private readonly ITreeListController _controller;
	private readonly Action _focusList;
	private readonly Action<bool> _noMatchesChanged;

	private bool _isUpdating;
	private bool _isComposing;

	internal TreeListFilterOverlay(TextBox box, ITreeListController controller, Action focusList, Action<bool> noMatchesChanged)
	{
		FilterBox = box;

		_controller = controller;
		_focusList = focusList;
		_noMatchesChanged = noMatchesChanged;

		TreeListSeam.SetVisible(FilterBox, false);
		TreeListSeam.SetMargin(FilterBox, horizontal: Margin, vertical: Margin / 2.0);
		TreeListSeam.SetAccessibleName(FilterBox, controller.FilterAccessibleName);

		TreeListSeam.AttachEditBox(
			box: FilterBox,
			changed: HandleTextChanged,
			key: HandleKey,
			lostFocus: () => { },
			compositionChanged: HandleCompositionChanged
		);
	}

	/// <summary>Whether the box is shown.</summary>
	internal bool IsOpen { get; private set; }

	/// <summary>Whether the box holds the keyboard focus, so its keys belong to it.</summary>
	internal bool HasFocus => IsOpen && FilterBox.IsKeyboardFocusWithin;

	/// <summary>The text box, which a test types into.</summary>
	internal TextBox FilterBox { get; }

	/// <summary>Shows the box with the text of the filter, or hides it; it never moves the keyboard focus.</summary>
	/// <param name="text">The filter text, or <see langword="null"/> while no filter is set.</param>
	/// <param name="rowCount">The number of rows that match.</param>
	/// <param name="layout">The layout of the list.</param>
	/// <param name="isEnabled">Whether the host allows the box; a box that is not allowed stays hidden.</param>
	internal void Update(string? text, int rowCount, TreeListViewLayout layout, bool isEnabled)
	{
		if (text is null || !isEnabled)
		{
			Close();
			return;
		}

		bool opening = !IsOpen;

		_isUpdating = true;

		try
		{
			double width = Math.Min(MaxBoxWidth, Math.Max(MinBoxWidth, layout.Width - (2.0 * Margin)));

			FilterBox.Width = width;
			FilterBox.Height = layout.RowHeight;

			TreeListSeam.SetVisible(FilterBox, true);

			_noMatchesChanged(text.Length > 0 && rowCount == 0);

			if (opening)
			{
				IsOpen = true;
				FilterBox.Text = text;
			}
			else if (!_isComposing && (FilterBox.Text ?? string.Empty) != text)
			{
				FilterBox.Text = text;
			}
		}
		finally
		{
			_isUpdating = false;
		}
	}

	/// <summary>Moves the keyboard focus to the open box and selects its text, so the next keys replace it.</summary>
	/// <remarks>
	/// Only a request to type a filter calls this; a filter that a host sets leaves the focus where it is.
	/// </remarks>
	internal void Focus()
	{
		if (!IsOpen)
			return;

		TreeListSeam.FocusElement(FilterBox);
		TreeListSeam.SelectRange(FilterBox, 0, (FilterBox.Text ?? string.Empty).Length);

		// A command that opens the box can come from a menu, whose closing gives the focus back to the list after the command ran.
		TreeListSeam.FocusElementLater(FilterBox, () => IsOpen);
	}

	internal void Close()
	{
		if (!IsOpen)
			return;

		IsOpen = false;
		_isComposing = false;

		TreeListSeam.SetVisible(FilterBox, false);
		_noMatchesChanged(false);
	}

	private void HandleTextChanged(string text)
	{
		if (!_isUpdating && IsOpen && !_isComposing)
			_controller.SetFilterText(text);
	}

	/// <summary>
	/// Tells the box that a composition of an input method editor began or ended; the filter follows the finished text.
	/// </summary>
	internal void HandleCompositionChanged(bool isComposing)
	{
		if (_isComposing == isComposing)
			return;

		_isComposing = isComposing;

		if (!isComposing && IsOpen && !_isUpdating)
			_controller.SetFilterText(FilterBox.Text ?? string.Empty);
	}

	/// <summary>Reacts to a key of the box.</summary>
	/// <returns>
	/// <see langword="false"/> while a composition runs, because the input method editor owns
	/// the key then; otherwise, <see langword="true"/>.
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
