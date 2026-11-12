#if AVALONIATREELIST
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIATREELIST

#if AVALONIATREELIST

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif
/// <summary>The inline rename box of a list: a text box over the label of the row being edited, and the message below it.</summary>
internal sealed class TreeListRenameOverlay
{
	private readonly Canvas _canvas;
	private readonly ITreeListController _controller;
	private readonly Action _focusList;
	private readonly Action<Exception>? _reportFault;
	private readonly TextBox _box;
	private readonly Border _messageFrame = new() { Padding = new Thickness(left: 6.0, top: 2.0, right: 6.0, bottom: 2.0), BorderThickness = new Thickness(1.0) };
	private readonly TextBlock _message = new();

	private bool _isOpen;
	private bool _isUpdating;
	private bool _isCommitting;
	private bool _isComposing;

	// The selection of the state follows the text, so it applies when the box opens and when the user cycles it, and never while the user types.
	private bool _isSelectionRequested;

	private double _boxLeft;
	private double _boxTop;

	internal TreeListRenameOverlay(Canvas canvas, ITreeListController controller, Action focusList, Action<Exception>? reportFault)
	{
		_canvas = canvas;
		_controller = controller;
		_focusList = focusList;
		_reportFault = reportFault;
		_box = TreeListSeam.CreateEditBox();

		_messageFrame.Child = _message;

		TreeListSeam.SetVisible(_box, false);
		TreeListSeam.SetVisible(_messageFrame, false);

		TreeListSeam.SetZIndex(_box, 20);
		TreeListSeam.SetZIndex(_messageFrame, 21);

		TreeListSeam.AttachEditBox(box: _box, changed: HandleTextChanged, key: HandleKey, lostFocus: HandleLostFocus, compositionChanged: HandleCompositionChanged);

		_canvas.Children.Add(_box);
		_canvas.Children.Add(_messageFrame);
	}

	/// <summary>Whether the box is open.</summary>
	internal bool IsOpen => _isOpen;

	/// <summary>Whether an input method editor is composing text in the box, which is not part of the name yet.</summary>
	internal bool IsComposing => _isComposing;

	/// <summary>The text box, which a test types into.</summary>
	internal TextBox EditBox => _box;

	/// <summary>Tells whether a point of the list is inside the open box, so a press on the box does not count as a press on the list.</summary>
	internal bool Contains(double x, double y) =>
		_isOpen && x >= _boxLeft && x <= _boxLeft + _box.Width && y >= _boxTop && y <= _boxTop + _box.Height;

	internal void Update(TreeListEditState? state, TreeListViewLayout layout, double offset, TreeListTheme theme)
	{
		if (state is null)
		{
			Close();
			return;
		}

		IReadOnlyList<TreeListRow> rows = _controller.GetRows(state.RowIndex, 1);
		TreeListRow? row = rows.Count > 0 ? rows[0] : null;

		if (row is null)
		{
			Close();
			return;
		}

		double left = (row.Depth * layout.IndentWidth) + TreeListRowVisual.ExpanderWidth + TreeListRowVisual.IconWidth - 2.0;
		double top = (state.RowIndex * layout.RowHeight) - offset;

		bool opening = !_isOpen;

		_isUpdating = true;

		try
		{
			_box.Width = Math.Max(120.0, layout.Width - left - 8.0);
			_box.Height = layout.RowHeight;
			_box.Background = theme.EditBackground;
			_box.Foreground = theme.EditForeground;
			_box.BorderBrush = state.Issue is null ? theme.FocusBorder : (state.Issue.Severity == TreeListEditSeverity.Error ? theme.ErrorForeground : theme.WarningForeground);

			_boxLeft = left;
			_boxTop = top;

			Canvas.SetLeft(_box, left);
			Canvas.SetTop(_box, top);
			TreeListSeam.SetVisible(_box, true);

			if (opening)
			{
				_isOpen = true;
				_box.Text = state.Text;
			}

			if (opening || _isSelectionRequested)
			{
				NameSelectionRange selection = state.Selection;

				TreeListSeam.SelectRange(_box, selection.Start, selection.Length);
				_isSelectionRequested = false;
			}

			UpdateMessage(issue: state.Issue, left, top: top + layout.RowHeight, theme);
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
		TreeListSeam.SetVisible(_messageFrame, false);
	}

	private void UpdateMessage(TreeListEditIssue? issue, double left, double top, TreeListTheme theme)
	{
		if (issue is null)
		{
			TreeListSeam.SetVisible(_messageFrame, false);
			return;
		}

		_message.Text = issue.Message;
		_message.Foreground = issue.Severity == TreeListEditSeverity.Error ? theme.ErrorForeground : theme.WarningForeground;
		_messageFrame.Background = theme.EditBackground;
		_messageFrame.BorderBrush = _message.Foreground;

		Canvas.SetLeft(_messageFrame, left);
		Canvas.SetTop(_messageFrame, top);
		TreeListSeam.SetVisible(_messageFrame, true);
	}

	private void HandleTextChanged(string text)
	{
		if (!_isUpdating && _isOpen && !_isComposing)
			_controller.SetEditText(text);
	}

	/// <summary>Tells the box that a composition of an input method editor began or ended.</summary>
	/// <remarks>
	/// The name is validated when the composition ends, because the unfinished text is not a name yet.
	/// </remarks>
	internal void HandleCompositionChanged(bool isComposing)
	{
		if (_isComposing == isComposing)
			return;

		_isComposing = isComposing;

		if (!isComposing && _isOpen && !_isUpdating)
			_controller.SetEditText(_box.Text ?? string.Empty);
	}

	/// <summary>Reacts to a key of the box.</summary>
	/// <returns>
	/// <see langword="false"/> while a composition runs, because the input method editor owns Enter, Escape and F2 then and the key
	/// must reach it; otherwise, <see langword="true"/>.
	/// </returns>
	internal bool HandleKey(TreeListEditBoxKind key)
	{
		if (_isComposing)
			return false;

		switch (key)
		{
			case TreeListEditBoxKind.Enter:
				_ = CommitAsync(cancelWhenRefused: false);
				break;

			case TreeListEditBoxKind.Escape:
				_controller.CancelEdit();
				_focusList();
				break;

			default:
				_isSelectionRequested = true;
				_controller.CycleEditSelection();
				break;
		}

		return true;
	}

	private void HandleLostFocus()
	{
		if (_isOpen && !_isUpdating && !_isCommitting)
			_ = CommitAsync(cancelWhenRefused: true);
	}

	private async Task CommitAsync(bool cancelWhenRefused)
	{
		if (_isCommitting)
			return;

		_isCommitting = true;

		try
		{
			TreeListEditOutcome outcome = await _controller.CommitEditAsync(_box.Text ?? string.Empty).ConfigureAwait(true);

			if (outcome is TreeListEditOutcome.Rejected or TreeListEditOutcome.Failed)
			{
				if (cancelWhenRefused)
					_controller.CancelEdit();
				else
					TreeListSeam.FocusElement(_box);
			}

			if (_controller.Edit is null)
				_focusList();
		}
		catch (Exception exception)
		{
			_reportFault?.Invoke(exception);
			_controller.CancelEdit();
		}
		finally
		{
			_isCommitting = false;
		}
	}
}
