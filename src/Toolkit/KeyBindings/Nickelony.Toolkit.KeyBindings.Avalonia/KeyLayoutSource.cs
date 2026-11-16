using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Supplies the keyboard layout that is active in an Avalonia window, so a stroke by position resolves to the key
/// the user finds at its place.
/// </summary>
/// <remarks>
/// <para>
/// Avalonia has no call that lists a layout, so the source reads it in one of two ways, by platform.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// On Windows, the source asks the operating system for the layout of the UI thread
/// that created it. It reads the virtual key of each place of the position set and the label of each punctuation cap,
/// and it reads again when the handle of the layout differs on a read of <see cref="Current"/> or on a key press
/// of its scope.
/// </description>
/// </item>
/// <item>
/// <description>
/// On macOS and Linux, the source learns the layout from the presses of its scope. It records the pair of place
/// and key of each unmodified press, and the label of a punctuation key from the <see cref="KeyEventArgs.KeySymbol"/>
/// of that press.
/// </description>
/// </item>
/// </list>
/// <para>
/// On macOS and Linux, a learned layout has three consequences:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A place it has not seen answers <see langword="null"/>, never the US key, so the conflict check treats the place
/// as positional and the display shows the canonical text.
/// </description>
/// </item>
/// <item>
/// <description>
/// A pair that contradicts a stored pair means the layout changed, so the source drops every stored pair, keeps the new
/// one and raises <see cref="Changed"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A label learned from a press reaches a menu at its next rebuild, because the source raises no event for it.
/// </description>
/// </item>
/// </list>
/// <para>
/// Create the source on the UI thread and pass it as <see cref="KeyBindingServiceOptions.LayoutSource"/>.
/// It holds a handler on the scope until <see cref="Dispose"/>.
/// </para>
/// </remarks>
public sealed partial class KeyLayoutSource : IKeyLayoutSource, IDisposable
{
	private readonly InputElement _scope;
	private readonly Dictionary<KeyCode, KeyCode> _learnedKeys = [];
	private readonly Dictionary<KeyCode, string> _learnedLabels = [];

	/// <summary>Creates a source that observes the key presses of a scope.</summary>
	/// <param name="scope">
	/// The element whose key presses the source observes, such as the window that routes every key press
	/// to the adapter.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
	public KeyLayoutSource(InputElement scope)
		: this(scope, OperatingSystem.IsWindows() ? KeyboardLayoutPrimitives.Windows : null) { }

	internal KeyLayoutSource(InputElement scope, KeyboardLayoutPrimitives? primitives)
	{
		ArgumentNullException.ThrowIfNull(scope);

		_scope = scope;
		_primitives = primitives;

		if (primitives is null)
		{
			// A place that no press has shown is unknown, so the source starts with no place at all and never with the US key.
			_layout = new KeyLayout(keysByPosition: new Dictionary<KeyCode, KeyCode>(), labelsByKey: new Dictionary<KeyCode, string>());
		}
		else
		{
			_threadId = primitives.GetCurrentThreadId();

			nint handle = primitives.GetLayout(_threadId);

			Swap(handle, WindowsKeyLayoutReader.Read(primitives, handle));
		}

		_scope.AddHandler(routedEvent: InputElement.KeyDownEvent, handler: HandleKeyDown, routes: RoutingStrategies.Tunnel, handledEventsToo: true);
	}

	/// <summary>Stops observing the key presses of the scope.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_scope.RemoveHandler(InputElement.KeyDownEvent, HandleKeyDown);
	}

	private void HandleKeyDown(object? sender, KeyEventArgs e)
	{
		if (_primitives is not null)
			Refresh();
		else
			Learn(e);
	}

	// An unmodified press reports the key that the layout gives its place, whatever the platform does to a key that a modifier changed.
	private void Learn(KeyEventArgs e)
	{
		if (e.KeyModifiers != AvaloniaKeyModifiers.None)
			return;

		KeyCode? position = PhysicalKeyConversion.ToPosition(e.PhysicalKey);
		KeyCode? key = e.Key is Key.ImeProcessed or Key.DeadCharProcessed ? null : KeyCodeConversion.ToKeyCode(e.Key);

		if (position is not { } place || key is not { } pressed)
			return;

		bool contradicts;

		lock (_gate)
		{
			contradicts = _learnedKeys.TryGetValue(place, out KeyCode known) && known != pressed;

			if (contradicts)
			{
				_learnedKeys.Clear();
				_learnedLabels.Clear();
			}

			_learnedKeys[place] = pressed;

			if (pressed is not (>= KeyCode.D0 and <= KeyCode.Z) && ReadLabel(e.KeySymbol) is { } label)
				_learnedLabels[pressed] = label;

			_layout = new KeyLayout(keysByPosition: _learnedKeys, labelsByKey: _learnedLabels);
		}

		if (contradicts)
			RaiseChanged();
	}

	private static string? ReadLabel(string? keySymbol)
	{
		if (string.IsNullOrWhiteSpace(keySymbol) || keySymbol.Any(char.IsControl))
			return null;

		return keySymbol.ToUpperInvariant();
	}
}
