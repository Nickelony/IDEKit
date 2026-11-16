namespace Nickelony.Toolkit.KeyBindings.Testing;

/// <summary>
/// A keyboard that presses a place under a layout and returns the key press that a toolkit adapter would build
/// from the event.
/// </summary>
internal sealed class FakeKeyboard(KeyLayout layout) : IKeyLayoutSource
{
	/// <inheritdoc/>
	public KeyLayout Current { get; private set; } = layout;

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <summary>Replaces the active layout and raises <see cref="Changed"/>.</summary>
	internal void Switch(KeyLayout layout)
	{
		Current = layout;
		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Presses the place named by a key of the position set, which reports the key the layout gives it.
	/// </summary>
	internal KeyPress Press(KeyCode position, KeyModifiers modifiers = KeyModifiers.None) => new(key: Current.GetKey(position), position, modifiers);

	/// <summary>Presses the place of a key of the position set the way a dead key does, which reports no key.</summary>
	internal static KeyPress PressDeadKey(KeyCode position, KeyModifiers modifiers = KeyModifiers.None) => new(key: null, position, modifiers);

	/// <summary>
	/// Presses the place that the layout gives a key, as a user who looks for the cap labeled with the key does.
	/// </summary>
	internal KeyPress PressKey(KeyCode key, KeyModifiers modifiers = KeyModifiers.None)
	{
		foreach (KeyCode position in Enum.GetValues<KeyCode>())
		{
			if (TestKeyLayouts.IsPlace(position) && Current.GetKey(position) == key)
				return Press(position, modifiers);
		}

		throw new ArgumentException($"No place of the layout gives {key}.", nameof(key));
	}

	/// <summary>The number of subscribers of <see cref="Changed"/>.</summary>
	internal int SubscriberCount => Changed?.GetInvocationList().Length ?? 0;
}
