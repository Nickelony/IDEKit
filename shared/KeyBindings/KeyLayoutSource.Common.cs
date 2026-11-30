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
	/// or the thread that read <see cref="Current"/> first after a switch that raised no event. A handler that calls
	/// <see cref="ReadKeyNames"/> moves to the UI thread first, because that call refuses any other thread.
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

	/// <summary>
	/// Reads the names that the keyboard layout of the source gives the modifiers and the named keys, as the layout
	/// spells them, such as <c>STRG</c> and <c>ENTF</c> on a German layout.
	/// </summary>
	/// <returns>
	/// The names of the layout, which a host sets as the <c>Names</c> of a <see cref="KeyDisplayProfile"/>. It is
	/// <see cref="KeyNameProfile.Neutral"/> where the source reads no layout of the operating system, such as off
	/// Windows, and when the system gives no names, so the display profile spells every word.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The source reads the layout of the operating system and the call is not on the thread that created it.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A host takes these names to write the words of the keyboard instead of the words of its interface language,
	/// which <see cref="KeyNameProfile.ForCulture(System.Globalization.CultureInfo)"/> gives. The names are verbatim:
	/// Windows answers each key in the case and the spelling its layout has, which is often capitals, sometimes
	/// without accents, and not always the word of the key cap (<c>BILD-NACH-OBEN</c> for Page Up on a German layout).
	/// </para>
	/// <para>
	/// Windows names a key for the layout of the calling thread, so the call refuses any thread but the one that created
	/// the source, as a dispatcher refuses access from another thread, and a wrong layout never reads as a layout
	/// that names nothing. The result is a snapshot; a host that follows a layout switch reads it again after
	/// <see cref="Changed"/>, on that thread.
	/// </para>
	/// </remarks>
	public KeyNameProfile ReadKeyNames()
	{
		if (_primitives is null)
			return KeyNameProfile.Neutral;

		if (_primitives.GetCurrentThreadId() != _threadId)
			throw new InvalidOperationException("Call ReadKeyNames on the thread that created the source, because Windows names the keys of the layout of the calling thread.");

		return WindowsKeyNameReader.Read(_primitives, _threadId);
	}

	private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

	private void Swap(nint handle, KeyLayout layout)
	{
		_handle = handle;
		_layout = layout;
	}
}
