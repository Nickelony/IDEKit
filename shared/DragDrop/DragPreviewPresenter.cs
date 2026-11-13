#if AVALONIADRAGDROP
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
#else
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIADRAGDROP

#if AVALONIADRAGDROP

namespace Nickelony.Toolkit.DragDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragDrop.Wpf;

#endif
/// <summary>Shows what is dragged in a small window that follows the pointer, also outside the window of the source.</summary>
/// <remarks>
/// <para>
/// The drag of the operating system owns the pointer, so the preview follows it by polling the position of the pointer on a timer, which Windows,
/// macOS and X11 report for the whole screen. Where the system reports none, the preview follows the positions that the window of the source sees,
/// and outside that window it stays where the pointer left, so the drop indicator and its text carry the feedback.
/// </para>
/// <para>
/// A presenter shows one preview at a time, and its members belong to the UI thread.
/// </para>
/// </remarks>
public sealed class DragPreviewPresenter
{
	private readonly PointerReader _readPointer;

	private object? _handle;

	private IDisposable? _timer;
	private IDisposable? _tracking;

	private bool _hasSeenPointer;

	private double _seenX;
	private double _seenY;

	/// <summary>Creates a presenter that reads the position of the pointer from the system.</summary>
	public DragPreviewPresenter()
		: this(DragDropSeam.TryReadPointer) { }

	// A test replaces the read of the pointer, which only a drag of the operating system has a meaning for.
	internal DragPreviewPresenter(PointerReader readPointer) => _readPointer = readPointer;

	/// <summary>Reads the position of the pointer on the screen for the preview a handle stands for.</summary>
	/// <param name="handle">The preview that the seam created.</param>
	/// <param name="screenX">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="screenY">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="false"/> when the system reports no position for that preview.</returns>
	internal delegate bool PointerReader(object handle, out double screenX, out double screenY);

	/// <summary>The preview that the seam created, or <see langword="null"/> while none is shown.</summary>
	internal object? Handle => _handle;

	/// <summary>Opens the preview and starts to follow the pointer; a preview that is open closes first.</summary>
	/// <param name="owner">The element that starts the drag, which names the window the preview belongs to.</param>
	/// <param name="text">The text of the preview.</param>
	/// <param name="background">The background of the preview.</param>
	/// <param name="foreground">The color of the text.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public void Show(Element owner, string text, Brush background, Brush foreground)
	{
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(background);
		ArgumentNullException.ThrowIfNull(foreground);

		Close();

		_handle = DragDropSeam.CreatePreview(owner, text, background, foreground);
		_tracking = DragDropSeam.TrackPointer(owner, HandleSeen);
		_timer = DragDropSeam.StartTimer(TimeSpan.FromMilliseconds(16.0), Move);

		Move();
	}

	/// <summary>Closes the preview and stops following the pointer; a presenter with no preview does nothing.</summary>
	public void Close()
	{
		_timer?.Dispose();
		_timer = null;

		_tracking?.Dispose();
		_tracking = null;

		_hasSeenPointer = false;

		if (_handle is not null)
			DragDropSeam.ClosePreview(_handle);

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
			DragDropSeam.MovePreview(_handle, x, y);
		else if (_hasSeenPointer)
			DragDropSeam.MovePreview(_handle, _seenX, _seenY);
	}
}
