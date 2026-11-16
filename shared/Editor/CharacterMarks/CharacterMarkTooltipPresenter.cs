using Nickelony.CodeKit.Editor.CharacterMarks;
#if AVALONIA
using Avalonia;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.CharacterMarks;

#endif // AVALONIA

/// <summary>
/// Shows the description of the marked character under the pointer in a tooltip that closes when the pointer leaves
/// the mark.
/// </summary>
/// <remarks>
/// <para>
/// The tooltip opens as soon as the pointer is over the box of a mark and moves with the pointer from one mark
/// to the next.
/// </para>
/// <para>
/// It closes when the pointer leaves the mark or the text view, and when the text view lays
/// out its lines again, because the text moved.
/// </para>
/// <para>
/// Use it on the thread of its text view.
/// </para>
/// </remarks>
internal sealed class CharacterMarkTooltipPresenter : IDisposable
{
	private readonly TextView _textView;
	private readonly Func<IReadOnlyList<CharacterMark>> _getMarks;
	private readonly IDisposable _subscription;

	private IDisposable? _tooltip;
	private bool _isDisposed;

	/// <param name="textView">The text view whose pointer decides which mark shows its description.</param>
	/// <param name="getMarks">Returns the marks of the text view's document in its current version.</param>
	internal CharacterMarkTooltipPresenter(TextView textView, Func<IReadOnlyList<CharacterMark>> getMarks)
	{
		_textView = textView;
		_getMarks = getMarks;

		_subscription = CharacterMarkSeam.SubscribePointer(textView, moved: Update, left: Hide);
		textView.VisualLinesChanged += HandleVisualLinesChanged;
	}

	/// <summary>
	/// The description that the open tooltip shows, or <see langword="null"/> while no tooltip is open.
	/// </summary>
	internal string? ShownDescription { get; private set; }

	/// <summary>Opens, moves or closes the tooltip for a pointer at a position of the text view.</summary>
	/// <param name="position">The pointer position in the coordinate space of the text view.</param>
	internal void Update(Point position)
	{
		if (_isDisposed)
			return;

		if (FindMarkAt(position) is not { } mark)
		{
			Hide();
			return;
		}

		if (ShownDescription == mark.Description)
			return;

		Hide();
		Show(mark);
	}

	/// <summary>Closes the tooltip.</summary>
	internal void Hide()
	{
		_tooltip?.Dispose();

		_tooltip = null;
		ShownDescription = null;
	}

	public void Dispose()
	{
		if (_isDisposed)
			return;

		Hide();

		_isDisposed = true;

		_subscription.Dispose();
		_textView.VisualLinesChanged -= HandleVisualLinesChanged;
	}

	private void HandleVisualLinesChanged(object? sender, EventArgs e) => Hide();

	private CharacterMark? FindMarkAt(Point position)
	{
		if (!_textView.VisualLinesValid || _textView.Document is not { } document)
			return null;

		// The floor of the position is the character that the point lies in, where the nearest edge would pick the character after the box.
		if (_textView.GetPositionFloor(position + _textView.ScrollOffset) is not { } textPosition)
			return null;

		return CharacterMarkOperations.FindAt(_getMarks(), document.GetOffset(textPosition.Location));
	}

	private void Show(CharacterMark mark)
	{
		_tooltip = CharacterMarkSeam.ShowTooltip(_textView, mark.Description);
		ShownDescription = mark.Description;
	}
}
