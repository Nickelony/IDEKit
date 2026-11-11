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
/// <summary>A small window that shows what is dragged and follows the pointer, also outside the window of the list.</summary>
/// <remarks>
/// The drag of the operating system owns the pointer, so the preview follows it by polling the cursor position on a timer. Only Windows reports
/// the position outside the application. Elsewhere the preview follows the positions that the window of the list sees, and outside that window
/// it stays where the pointer left, so the drop indicator and its text carry the feedback.
/// </remarks>
internal sealed class TreeListDragPreview
{
	private object? _handle;

	private IDisposable? _timer;
	private IDisposable? _tracking;

	private bool _hasSeenPointer;

	private double _seenX;
	private double _seenY;

	internal void Show(Element owner, string text, TreeListTheme theme)
	{
		Close();

		_handle = TreeListSeam.CreatePreview(owner, text, background: theme.PreviewBackground, foreground: theme.PreviewForeground);
		_tracking = TreeListSeam.TrackPointer(owner, HandleSeen);
		_timer = TreeListSeam.StartTimer(TimeSpan.FromMilliseconds(16.0), Move);

		Move();
	}

	internal void Close()
	{
		_timer?.Dispose();
		_timer = null;

		_tracking?.Dispose();
		_tracking = null;

		_hasSeenPointer = false;

		if (_handle is not null)
			TreeListSeam.ClosePreview(_handle);

		_handle = null;
	}

	private void HandleSeen(double x, double y)
	{
		_seenX = x;
		_seenY = y;
		_hasSeenPointer = true;

		Move();
	}

	private void Move()
	{
		if (_handle is null)
			return;

		if (TreeListCursorInterop.TryGetPosition(out double x, out double y))
			TreeListSeam.MovePreview(_handle, x, y);
		else if (_hasSeenPointer)
			TreeListSeam.MovePreview(_handle, _seenX, _seenY);
	}
}
