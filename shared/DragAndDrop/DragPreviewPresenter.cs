#if AVALONIA
using Element = Avalonia.Controls.Control;
using PreviewTemplate = Avalonia.Controls.Templates.IDataTemplate;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using Element = System.Windows.FrameworkElement;
using PreviewTemplate = System.Windows.DataTemplate;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA
/// <summary>
/// Shows what is dragged in a small window that follows the pointer, also outside the window of the source.
/// </summary>
/// <remarks>
/// <para>
/// The drag of the operating system owns the pointer, so the preview follows
/// it by polling the position of the pointer on a timer, which Windows, macOS and X11 report for the whole screen.
/// Where the system reports none, the preview follows the positions that the window of the source sees,
/// and outside that window it stays where the pointer left, so the drop indicator and its text carry the feedback.
/// </para>
/// <para>
/// A presenter shows one preview at a time, and its members belong to the UI thread. The presenter owns a timer, a
/// subscription and a window while a preview is open, so its owner disposes it when the owner is done with drags,
/// which closes an open preview.
/// </para>
/// </remarks>
public sealed class DragPreviewPresenter : IDisposable
{
	// The presenter whose preview is open on this thread, which ShownHeight reads for a target that did not start the drag. A preview is a
	// window of the thread of its presenter and can be read only there, so a target on another UI thread sees none.
	[ThreadStatic]
	private static DragPreviewPresenter? t_shown;

	private readonly PointerReader _readPointer;

	private IDisposable? _timer;
	private IDisposable? _tracking;

	private bool _isDisposed;
	private bool _hasSeenPointer;

	private double _seenX;
	private double _seenY;

	/// <summary>Creates a presenter that reads the position of the pointer from the system.</summary>
	public DragPreviewPresenter()
		: this(DragAndDropSeam.TryReadPointer) { }

	// A test replaces the read of the pointer, which only a drag of the operating system has a meaning for.
	internal DragPreviewPresenter(PointerReader readPointer) => _readPointer = readPointer;

	/// <summary>Reads the position of the pointer on the screen for the preview a handle stands for.</summary>
	/// <param name="handle">The preview that the seam created.</param>
	/// <param name="screenX">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="screenY">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="false"/> when the system reports no position for that preview.</returns>
	internal delegate bool PointerReader(object handle, out double screenX, out double screenY);

	/// <summary>The preview that the seam created, or <see langword="null"/> while none is shown.</summary>
	internal object? Handle { get; private set; }

	/// <summary>
	/// The control that draws the open preview, which a test reads, or <see langword="null"/> while none is shown.
	/// </summary>
	internal DragPreview? Preview => Handle is null ? null : DragAndDropSeam.FindPreview(Handle);

	/// <summary>
	/// The height in device-independent pixels of the preview that is open in this process, or <c>0</c> while none is
	/// shown or it has no size yet.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The preview sits a little below and to the right of the pointer, so a control that draws its own text beside the
	/// pointer during the drag places it this far below the preview, and its text does not lie under the window.
	/// </para>
	/// <para>
	/// The value is not that of the presenter of the control because the target of a drag is often not the control that
	/// started it, and the system runs one drag at a time. It is the preview that is open on the calling thread: a target
	/// that runs on another UI thread than the source, as a second window thread of a WPF application does, sees <c>0</c>
	/// and places its text as it does with no preview.
	/// </para>
	/// </remarks>
	public static double ShownHeight => t_shown?.Handle is { } handle ? DragAndDropSeam.GetPreviewHeight(handle) : 0.0;

	/// <summary>Opens the preview and starts to follow the pointer; a preview that is open closes first.</summary>
	/// <param name="owner">
	/// The element that starts the drag, which names the window the preview belongs to and whose resources and font give
	/// the look.
	/// </param>
	/// <param name="model">What the preview shows.</param>
	/// <param name="contentTemplate">
	/// The template that draws the model, or <see langword="null"/> for the one of the theme, which draws its label.
	/// </param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The presenter was disposed.</exception>
	/// <remarks>
	/// The preview resolves each key of <see cref="DragAndDropResourceKeys"/> that names
	/// a <see cref="DragPreview"/> once, on <paramref name="owner"/>, so a value that a host set on an ancestor
	/// of the owner or in its theme reaches the window, which does not inherit from that ancestor.
	/// The window takes the font family and the font size of <paramref name="owner"/> for the same reason, so the label
	/// draws in the font of the list it was dragged from; a style of the preview that sets a font still wins.
	/// </remarks>
	public void Show(Element owner, DragPreviewModel model, PreviewTemplate? contentTemplate = null)
	{
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(model);
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		Close();

		Handle = DragAndDropSeam.CreatePreview(owner, model, contentTemplate);
		t_shown = this;

		_tracking = DragAndDropSeam.TrackPointer(owner, HandleSeen);
		_timer = DragAndDropSeam.StartTimer(TimeSpan.FromMilliseconds(16.0), Move);

		Move();
	}

	/// <summary>
	/// Closes the preview and stops following the pointer; a presenter with no preview, or one that was disposed,
	/// does nothing.
	/// </summary>
	public void Close()
	{
		_timer?.Dispose();
		_timer = null;

		_tracking?.Dispose();
		_tracking = null;

		_hasSeenPointer = false;

		// The members let go of the preview first, so a window that fails to close is not reported as open afterwards.
		object? handle = Handle;

		Handle = null;

		if (ReferenceEquals(t_shown, this))
			t_shown = null;

		if (handle is not null)
			DragAndDropSeam.ClosePreview(handle);
	}

	/// <summary>
	/// Closes an open preview and ends the presenter, so <see cref="Show"/> throws afterwards; a second call does nothing.
	/// </summary>
	public void Dispose()
	{
		_isDisposed = true;

		Close();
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
		if (Handle is null)
			return;

		if (_readPointer(Handle, out double x, out double y))
			DragAndDropSeam.MovePreview(Handle, x, y);
		else if (_hasSeenPointer)
			DragAndDropSeam.MovePreview(Handle, _seenX, _seenY);
	}
}
