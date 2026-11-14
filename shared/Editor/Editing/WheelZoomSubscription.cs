using Nickelony.CodeKit.Editor.Zoom;
#if AVALONIAEDIT
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif

/// <summary>Zooms the font of an editor with the mouse wheel while Ctrl is held.</summary>
/// <remarks>
/// <para>
/// A turn of the wheel with Ctrl held changes <c>FontSize</c> by the step of <see cref="WheelZoomOptions"/>, and the editor
/// does not scroll. A trackpad sends many small deltas, so the zoom adds them up with a <see cref="WheelZoomAccumulator"/> and changes the size
/// once for each whole notch.
/// </para>
/// <para>
/// A host that keeps the font size of several editors in step, or in its settings, follows <see cref="FontSizeChanged"/>. The handler listens
/// before the editor does, so no other control scrolls under the zoom. Create it on the thread of the editor and dispose it before the editor goes.
/// </para>
/// </remarks>
public sealed class WheelZoomSubscription : IDisposable
{
	private readonly TextEditor _editor;
	private readonly WheelZoomOptions _options;
	private readonly WheelZoomAccumulator _accumulator;

	private bool _isDisposed;

	/// <param name="editor">The editor whose font the wheel zooms.</param>
	/// <param name="options">The bounds and the step of the zoom, or <see langword="null"/> for <see cref="WheelZoomOptions.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public WheelZoomSubscription(TextEditor editor, WheelZoomOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;
		_options = options ?? WheelZoomOptions.Default;

		// A WPF wheel reports 120 for one notch, and an Avalonia wheel reports 1.
#if AVALONIAEDIT
		_accumulator = new WheelZoomAccumulator(notchSize: 1.0);
		_editor.AddHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel, RoutingStrategies.Tunnel);
#else
		_accumulator = new WheelZoomAccumulator(notchSize: 120.0);
		_editor.PreviewMouseWheel += HandleMouseWheel;
#endif
	}

	/// <summary>Raised after a turn of the wheel changed the font size of the editor.</summary>
	public event EventHandler? FontSizeChanged;

	/// <summary>Zooms by a wheel delta, as the handler does for a turn of the wheel with Ctrl held.</summary>
	/// <param name="delta">The delta in the units of the engine's wheel events; a positive delta zooms in.</param>
	/// <returns>
	/// <see langword="true"/> when the font size changed; otherwise, <see langword="false"/>, for a notch that is unfinished or a size at its bound.
	/// </returns>
	public bool ZoomBy(double delta)
	{
		int steps = _accumulator.Add(delta);

		if (steps == 0)
			return false;

		double fontSize = _options.Zoom(_editor.FontSize, steps);

		if (fontSize == _editor.FontSize)
			return false;

		_editor.FontSize = fontSize;
		FontSizeChanged?.Invoke(this, EventArgs.Empty);

		return true;
	}

	/// <summary>Stops listening to the wheel of the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

#if AVALONIAEDIT
		_editor.RemoveHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel);
#else
		_editor.PreviewMouseWheel -= HandleMouseWheel;
#endif
	}

#if AVALONIAEDIT
	private void HandlePointerWheel(object? sender, PointerWheelEventArgs e)
	{
		if (e.KeyModifiers != KeyModifiers.Control)
			return;

		ZoomBy(e.Delta.Y);

		e.Handled = true;
	}
#else
	private void HandleMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (Keyboard.Modifiers != ModifierKeys.Control)
			return;

		ZoomBy(e.Delta);

		e.Handled = true;
	}
#endif // AVALONIAEDIT
}
