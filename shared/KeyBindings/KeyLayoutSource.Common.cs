#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

public sealed partial class KeyLayoutSource
{
	private readonly object _gate = new();

	// The calls that read the layout of the operating system, or null where this source learns the layout from the presses it sees.
	private readonly KeyboardLayoutPrimitives? _primitives;

	// The thread whose layout is the active one: the UI thread that created the source, because a validation reads the layout on a pool thread, where the
	// layout of the calling thread is the wrong one.
	private readonly uint _threadId;

	private KeyLayout _layout = KeyLayout.UsQwerty;
	private nint _handle;

	private bool _isDisposed;

	/// <inheritdoc/>
	/// <remarks>
	/// Raised on the thread that found the change, which is the UI thread of the key press or the language switch,
	/// or the thread that read <see cref="Current"/> first after a switch that raised no event.
	/// </remarks>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	/// <remarks>
	/// The source reads the layout again when the handle of the layout of the UI thread changed.
	/// </remarks>
	public KeyLayout Current
	{
		get
		{
			Refresh();

			lock (_gate)
				return _layout;
		}
	}

	/// <summary>
	/// Reads the layout again when the handle of the layout of the UI thread differs from the one it read last,
	/// and raises <see cref="Changed"/>.
	/// </summary>
	/// <remarks>
	/// A switch within one input language, such as US to US International, may raise no language event,
	/// so the source compares the handle on each read of <see cref="Current"/> and on each key press of its scope.
	/// A source that learns its layout from presses has nothing to compare.
	/// </remarks>
	public void Refresh()
	{
		if (_primitives is null || _isDisposed)
			return;

		nint handle = _primitives.GetLayout(_threadId);

		lock (_gate)
		{
			if (handle == _handle)
				return;

			Swap(handle, WindowsKeyLayoutReader.Read(_primitives, handle));
		}

		RaiseChanged();
	}

	private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

	private void Swap(nint handle, KeyLayout layout)
	{
		_handle = handle;
		_layout = layout;
	}
}
