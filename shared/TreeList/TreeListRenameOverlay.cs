#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA
/// <summary>
/// The inline rename box of a list: a text box over the label of the row being edited, and the message below it.
/// </summary>
/// <remarks>
/// The boxes are parts of the template of the view, so the overlay positions and fills them and leaves their look
/// to the theme. The text of the box starts where the label text of the row starts, as far as the inset of the box
/// allows: the box never enters the slot of the icon, so a box whose inset is larger than the gap before the label
/// has its text right of the label text by the excess.
/// </remarks>
internal sealed class TreeListRenameOverlay
{
	private readonly ITreeListController _controller;
	private readonly Action _focusList;
	private readonly Action<Exception>? _reportFault;
	private readonly Action<TreeListEditSeverity?> _issueChanged;

	private bool _isUpdating;
	private bool _isCommitting;

	// The selection of the state follows the text, so it applies when the box opens and when the user cycles it, and never while the user types.
	private bool _isSelectionRequested;

	private double _boxLeft;
	private double _boxTop;

	internal TreeListRenameOverlay(
		TextBox box,
		Border messageFrame,
		TextBlock message,
		ITreeListController controller,
		Action focusList,
		Action<Exception>? reportFault,
		Action<TreeListEditSeverity?> issueChanged
	)
	{
		EditBox = box;
		MessageFrame = messageFrame;
		MessageText = message;

		_controller = controller;
		_focusList = focusList;
		_reportFault = reportFault;
		_issueChanged = issueChanged;

		TreeListSeam.SetVisible(EditBox, false);
		TreeListSeam.SetVisible(MessageFrame, false);

		TreeListSeam.SetZIndex(EditBox, 20);
		TreeListSeam.SetZIndex(MessageFrame, 21);

		TreeListSeam.AttachEditBox(
			box: EditBox,
			changed: HandleTextChanged,
			key: HandleKey,
			lostFocus: HandleLostFocus,
			compositionChanged: HandleCompositionChanged
		);
	}

	/// <summary>Whether the box is open.</summary>
	internal bool IsOpen { get; private set; }

	/// <summary>
	/// Whether an input method editor is composing text in the box, which is not part of the name yet.
	/// </summary>
	internal bool IsComposing { get; private set; }

	/// <summary>The text box, which a test types into.</summary>
	internal TextBox EditBox { get; }

	/// <summary>The frame and the text of the message below the box, which a test reads.</summary>
	internal Border MessageFrame { get; }

	internal TextBlock MessageText { get; }

	/// <summary>
	/// Tells whether a point of the list is inside the open box, so a press on the box does not count as a press
	/// on the list.
	/// </summary>
	internal bool Contains(double x, double y) =>
		IsOpen && x >= _boxLeft && x <= _boxLeft + EditBox.Width && y >= _boxTop && y <= _boxTop + EditBox.Height;

	internal void Update(TreeListEditState? state, TreeListViewLayout layout, double offset)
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

		double labelX = TreeListRowElement.GetLabelLeft(row, layout);
		double top = (state.RowIndex * layout.RowHeight) - offset;

		bool opening = !IsOpen;

		_isUpdating = true;

		try
		{
			EditBox.Height = layout.RowHeight;

			// The inset of the text depends on the realized box, not on its width, so the box is read at the width for the label, and then placed.
			TreeListSeam.SetVisible(EditBox, true);

			double left = GetLeft(labelX, GetWidth(layout, labelX));

			EditBox.Width = GetWidth(layout, left);

			_boxLeft = left;
			_boxTop = top;

			Canvas.SetLeft(EditBox, left);
			Canvas.SetTop(EditBox, top);

			if (opening)
			{
				IsOpen = true;
				EditBox.Text = state.Text;
			}

			if (opening || _isSelectionRequested)
			{
				NameSelectionRange selection = state.Selection;

				TreeListSeam.SelectRange(EditBox, selection.Start, selection.Length);
				_isSelectionRequested = false;
			}

			UpdateMessage(issue: state.Issue, left, top: top + layout.RowHeight);
		}
		finally
		{
			_isUpdating = false;
		}

		if (opening)
		{
			TreeListSeam.FocusElement(EditBox);
			TreeListSeam.FocusElementLater(EditBox, () => IsOpen);
		}
	}

	// The box starts where the text of the label starts, less the inset of its own text, so the two texts line up, and never left of the gap before
	// the label, so the box does not touch the icon. A host box whose inset is larger than the gap ends up with its text right of the label.
	private double GetLeft(double labelX, double width)
	{
		double inset = TreeListSeam.TryGetTextInset(EditBox, width, out double measured)
			? measured
			: EditBox.BorderThickness.Left + EditBox.Padding.Left;

		return labelX - Math.Min(Math.Max(inset, 0.0), TreeListRowElement.LabelGap);
	}

	private static double GetWidth(TreeListViewLayout layout, double left) => Math.Max(120.0, layout.Width - left - 8.0);

	internal void Close()
	{
		if (!IsOpen)
			return;

		IsOpen = false;
		IsComposing = false;

		TreeListSeam.SetVisible(EditBox, false);
		TreeListSeam.SetVisible(MessageFrame, false);

		_issueChanged(null);
	}

	private void UpdateMessage(TreeListEditIssue? issue, double left, double top)
	{
		_issueChanged(issue?.Severity);

		if (issue is null)
		{
			TreeListSeam.SetVisible(MessageFrame, false);
			return;
		}

		MessageText.Text = issue.Message;

		Canvas.SetLeft(MessageFrame, left);
		Canvas.SetTop(MessageFrame, top);
		TreeListSeam.SetVisible(MessageFrame, true);
	}

	private void HandleTextChanged(string text)
	{
		if (!_isUpdating && IsOpen && !IsComposing)
			_controller.SetEditText(text);
	}

	/// <summary>Tells the box that a composition of an input method editor began or ended.</summary>
	/// <remarks>
	/// The name is validated when the composition ends, because the unfinished text is not a name yet.
	/// </remarks>
	internal void HandleCompositionChanged(bool isComposing)
	{
		if (IsComposing == isComposing)
			return;

		IsComposing = isComposing;

		if (!isComposing && IsOpen && !_isUpdating)
			_controller.SetEditText(EditBox.Text ?? string.Empty);
	}

	/// <summary>Reacts to a key of the box.</summary>
	/// <returns>
	/// <see langword="false"/> while a composition runs, because the input method editor owns Enter, Escape and F2
	/// then and the key must reach it; otherwise, <see langword="true"/>.
	/// </returns>
	internal bool HandleKey(TreeListEditBoxKind key)
	{
		if (IsComposing)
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
		if (IsOpen && !_isUpdating && !_isCommitting)
			_ = CommitAsync(cancelWhenRefused: true);
	}

	private async Task CommitAsync(bool cancelWhenRefused)
	{
		if (_isCommitting)
			return;

		_isCommitting = true;

		try
		{
			TreeListEditOutcome outcome = await _controller.CommitEditAsync(EditBox.Text ?? string.Empty).ConfigureAwait(true);

			if (outcome is TreeListEditOutcome.Rejected or TreeListEditOutcome.Failed)
			{
				if (cancelWhenRefused)
					_controller.CancelEdit();
				else
					TreeListSeam.FocusElement(EditBox);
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
