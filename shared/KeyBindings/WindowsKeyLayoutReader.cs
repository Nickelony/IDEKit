#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

/// <summary>
/// Reads the layout that the keyboard of Windows has at a handle: the key of each place and the label
/// of each punctuation cap.
/// </summary>
internal static class WindowsKeyLayoutReader
{
	/// <summary>Reads a layout through the primitives.</summary>
	/// <param name="primitives">The calls of the keyboard.</param>
	/// <param name="layout">The handle of the layout to read.</param>
	/// <returns>
	/// The layout, which leaves out each place that the layout fills with no key of the model, so that place
	/// stays positional.
	/// </returns>
	/// <remarks>
	/// The read runs the calls the other way from a press: the scan code of a place goes to the virtual
	/// key that the layout gives it, and the virtual key goes to its <see cref="KeyCode"/>. A letter and a main-row
	/// digit show their key name under every layout, so only a key outside them gets a label, which the layout types
	/// by itself with an empty keyboard state.
	/// </remarks>
	internal static KeyLayout Read(KeyboardLayoutPrimitives primitives, nint layout)
	{
		var keysByPosition = new Dictionary<KeyCode, KeyCode>();
		var labelsByKey = new Dictionary<KeyCode, string>();

		foreach ((int scanCode, KeyCode position) in WindowsKeyTable.s_places)
		{
			uint virtualKey = primitives.GetVirtualKey((uint)scanCode, layout);

			if (virtualKey == 0 || WindowsKeyTable.GetKey((int)virtualKey) is not { } key)
				continue;

			keysByPosition[position] = key;

			if (key is not (>= KeyCode.D0 and <= KeyCode.Z) && primitives.GetCapLabel(virtualKey, (uint)scanCode, layout) is { } label)
				labelsByKey[key] = label;
		}

		return new KeyLayout(keysByPosition, labelsByKey);
	}
}
