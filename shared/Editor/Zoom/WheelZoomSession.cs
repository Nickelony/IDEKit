using Nickelony.CodeKit.Editor.Zoom;
#if AVALONIA
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;

namespace Nickelony.CodeKit.Editor.Avalonia.Zoom;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Editor.Wpf.Zoom;

#endif // AVALONIA

/// <summary>Zooms the font of an editor with the mouse wheel while Ctrl is held.</summary>
/// <remarks>
/// <para>
/// A turn of the wheel with Ctrl held changes <c>FontSize</c> by the step of <see cref="WheelZoomOptions"/>,
/// and the editor does not scroll. A trackpad sends many small deltas, so the zoom adds
/// them up with a <see cref="WheelZoomAccumulator"/> and changes the size once for each whole notch.
/// </para>
/// <para>
/// A host that keeps the font
/// size of several editors in step, or in its settings, follows <see cref="FontSizeChanged"/>. The handler listens
/// before the editor does, so no other control scrolls under the zoom. Create it on the thread of the editor
/// and dispose it before the editor goes.
/// </para>
/// <para>
/// <see cref="IsEnabled"/> turns the wheel zoom off and on without disposing the session.
/// While it is off, the handler leaves the wheel to the editor, which scrolls, and <see cref="ZoomBy"/>,
/// <see cref="ZoomIn"/> and <see cref="ZoomOut"/> still zoom. After <see cref="Dispose"/> they zoom no more.
/// </para>
/// </remarks>
public sealed class WheelZoomSession : IDisposable
{
	private readonly TextEditor _editor;
	private readonly WheelZoomOptions _options;
	private readonly WheelZoomAccumulator _accumulator;

	private bool _isDisposed;

	/// <param name="editor">The editor whose font the wheel zooms.</param>
	/// <param name="options">
	/// The bounds and the step of the zoom, or <see langword="null"/> for <see cref="WheelZoomOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public WheelZoomSession(TextEditor editor, WheelZoomOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;
		_options = options ?? WheelZoomOptions.Default;

		// A WPF wheel reports 120 for one notch, and an Avalonia wheel reports 1.
#if AVALONIA
		_accumulator = new WheelZoomAccumulator(notchSize: 1.0);
		_editor.AddHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel, RoutingStrategies.Tunnel);
#else
		_accumulator = new WheelZoomAccumulator(notchSize: 120.0);
		_editor.PreviewMouseWheel += HandleMouseWheel;
#endif
	}

	/// <summary>
	/// Raised after the session changed the font size of the editor: a turn of the wheel,
	/// or a call of <see cref="ZoomBy"/>, <see cref="ZoomIn"/> or <see cref="ZoomOut"/>.
	/// </summary>
	public event EventHandler? FontSizeChanged;

	/// <summary>Whether the wheel zooms the font while Ctrl is held; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A turn of the wheel while it is <see langword="false"/> is left unhandled, so the editor
	/// scrolls as it would without the session. A host binds it to a setting, so the user turns the wheel zoom
	/// off without disposing the session.
	/// </remarks>
	public bool IsEnabled { get; set; } = true;

	/// <summary>Zooms by a wheel delta, as the handler does for a turn of the wheel with Ctrl held.</summary>
	/// <param name="delta">
	/// The delta in the units of the engine's wheel events, which are 120 for one notch in WPF and 1 in Avalonia;
	/// a positive delta zooms in. A host with a command that zooms by one step calls <see cref="ZoomIn"/> or
	/// <see cref="ZoomOut"/> and needs no notch size.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the font size changed; otherwise, <see langword="false"/>, for a notch
	/// that is unfinished, a size at its bound, or a session that is disposed.
	/// </returns>
	/// <remarks>After <see cref="Dispose"/> the call returns <see langword="false"/> and changes nothing.</remarks>
	public bool ZoomBy(double delta) => !_isDisposed && ApplySteps(_accumulator.Add(delta));

	/// <summary>Zooms in by one step of the options, as a command or a key of the host does.</summary>
	/// <returns>
	/// <see langword="true"/> when the font size changed; <see langword="false"/> for a size at its bound
	/// or a session that is disposed.
	/// </returns>
	/// <remarks>
	/// The step does not pass through the accumulator, so the rest of an unfinished notch of a trackpad neither
	/// adds to it nor is lost. After <see cref="Dispose"/> the call returns <see langword="false"/> and changes nothing.
	/// </remarks>
	public bool ZoomIn() => ApplySteps(steps: 1);

	/// <summary>Zooms out by one step of the options, as a command or a key of the host does.</summary>
	/// <returns>
	/// <see langword="true"/> when the font size changed; <see langword="false"/> for a size at its bound
	/// or a session that is disposed.
	/// </returns>
	/// <remarks>
	/// The step does not pass through the accumulator, as <see cref="ZoomIn"/> says. After <see cref="Dispose"/> the call
	/// returns <see langword="false"/> and changes nothing.
	/// </remarks>
	public bool ZoomOut() => ApplySteps(steps: -1);

	/// <summary>Stops listening to the wheel of the editor.</summary>
	/// <remarks>
	/// <see cref="ZoomBy"/>, <see cref="ZoomIn"/> and <see cref="ZoomOut"/> do nothing after the call and return
	/// <see langword="false"/>, so a command that outlives the editor changes no font size and raises no event.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

#if AVALONIA
		_editor.RemoveHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel);
#else
		_editor.PreviewMouseWheel -= HandleMouseWheel;
#endif
	}

	private bool ApplySteps(int steps)
	{
		if (_isDisposed || steps == 0)
			return false;

		double fontSize = _options.Zoom(_editor.FontSize, steps);

		if (fontSize == _editor.FontSize)
			return false;

		_editor.FontSize = fontSize;
		FontSizeChanged?.Invoke(this, EventArgs.Empty);

		return true;
	}

	// The wheel handler of each engine passes the state of the modifiers and the delta here, so one rule decides whether a turn zooms.
	internal bool TryZoomWheel(bool isControlOnly, double delta)
	{
		if (!IsEnabled || !isControlOnly)
			return false;

		ZoomBy(delta);

		return true;
	}

#if AVALONIA
	private void HandlePointerWheel(object? sender, PointerWheelEventArgs e)
	{
		if (TryZoomWheel(e.KeyModifiers == KeyModifiers.Control, e.Delta.Y))
			e.Handled = true;
	}
#else
	private void HandleMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (TryZoomWheel(Keyboard.Modifiers == ModifierKeys.Control, e.Delta))
			e.Handled = true;
	}
#endif // AVALONIA
}
