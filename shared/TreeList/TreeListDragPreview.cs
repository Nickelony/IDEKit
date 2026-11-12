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
/// The drag of the operating system owns the pointer, so the preview follows it by polling the position of the pointer on a timer, which Windows,
/// macOS and X11 report for the whole screen. Where the system reports none, the preview follows the positions that the window of the list sees,
/// and outside that window it stays where the pointer left, so the drop indicator and its text carry the feedback.
/// </remarks>
internal sealed class TreeListDragPreview
{
	private readonly PointerReader _readPointer;

	private object? _handle;

	private IDisposable? _timer;
	private IDisposable? _tracking;

	private bool _hasSeenPointer;

	private double _seenX;
	private double _seenY;

	internal TreeListDragPreview()
		: this(TreeListSeam.TryReadPointer) { }

	// A test replaces the read of the pointer, which only a drag of the operating system has a meaning for.
	internal TreeListDragPreview(PointerReader readPointer) => _readPointer = readPointer;

	/// <summary>Reads the position of the pointer on the screen for the preview a handle stands for.</summary>
	/// <param name="handle">The preview that the seam created.</param>
	/// <param name="screenX">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="screenY">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="false"/> when the system reports no position for that preview.</returns>
	internal delegate bool PointerReader(object handle, out double screenX, out double screenY);

	/// <summary>The preview that the seam created, or <see langword="null"/> while none is shown.</summary>
	internal object? Handle => _handle;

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

	internal void HandleSeen(double x, double y)
	{
		_seenX = x;
		_seenY = y;
		_hasSeenPointer = true;

		Move();
	}

	internal void Move()
	{
		if (_handle is null)
			return;

		if (_readPointer(_handle, out double x, out double y))
			TreeListSeam.MovePreview(_handle, x, y);
		else if (_hasSeenPointer)
			TreeListSeam.MovePreview(_handle, _seenX, _seenY);
	}
}
