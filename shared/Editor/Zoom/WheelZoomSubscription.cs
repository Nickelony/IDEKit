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
/// <see cref="IsEnabled"/> turns the wheel zoom off and on without losing the subscription.
/// While it is off, the handler leaves the wheel to the editor, which scrolls, and <see cref="ZoomBy"/> still zooms.
/// </para>
/// </remarks>
public sealed class WheelZoomSubscription : IDisposable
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
	public WheelZoomSubscription(TextEditor editor, WheelZoomOptions? options = null)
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

	/// <summary>Raised after a turn of the wheel changed the font size of the editor.</summary>
	public event EventHandler? FontSizeChanged;

	/// <summary>Whether the wheel zooms the font while Ctrl is held; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A turn of the wheel while it is <see langword="false"/> is left unhandled, so the editor
	/// scrolls as it would without the subscription. A host binds it to a setting, so the user turns the wheel zoom
	/// off without losing the subscription.
	/// </remarks>
	public bool IsEnabled { get; set; } = true;

	/// <summary>Zooms by a wheel delta, as the handler does for a turn of the wheel with Ctrl held.</summary>
	/// <param name="delta">The delta in the units of the engine's wheel events; a positive delta zooms in.</param>
	/// <returns>
	/// <see langword="true"/> when the font size changed; otherwise, <see langword="false"/>, for a notch
	/// that is unfinished or a size at its bound.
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

#if AVALONIA
		_editor.RemoveHandler(InputElement.PointerWheelChangedEvent, HandlePointerWheel);
#else
		_editor.PreviewMouseWheel -= HandleMouseWheel;
#endif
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
