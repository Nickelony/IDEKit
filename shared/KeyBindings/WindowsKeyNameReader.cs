#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

/// <summary>
/// Reads the names that the keyboard layout of Windows gives the modifiers and the named keys, as
/// <c>GetKeyNameText</c> answers them.
/// </summary>
internal static class WindowsKeyNameReader
{
	// GetKeyNameText takes the scan code in bits 16 to 23. Bit 24 marks an extended key, which tells the arrows from the keypad,
	// and bit 25 asks for one name for the left and the right key of a modifier, so Ctrl is not read as Left Ctrl.
	private const int ScanCodeShift = 16;
	private const int ExtendedKeyFlag = 1 << 24;
	private const int SideBlindFlag = 1 << 25;

	// The generic virtual keys of the modifiers; MapVirtualKeyEx gives each the scan code of its left key.
	private static readonly (KeyModifiers Modifier, uint VirtualKey)[] s_modifiers =
	[
		(KeyModifiers.Control, 0x11),
		(KeyModifiers.Shift, 0x10),
		(KeyModifiers.Alt, 0x12),
	];

	// The navigation keys share their scan codes with the keypad, which MapVirtualKeyEx reports for them without the extended
	// prefix, so the table marks them and the read sets the flag itself.
	private static readonly (KeyCode Key, uint VirtualKey, bool IsExtended)[] s_keys =
	[
		(KeyCode.Backspace, 0x08, false),
		(KeyCode.Tab, 0x09, false),
		(KeyCode.Enter, 0x0D, false),
		(KeyCode.Escape, 0x1B, false),
		(KeyCode.Space, 0x20, false),
		(KeyCode.PageUp, 0x21, true),
		(KeyCode.PageDown, 0x22, true),
		(KeyCode.End, 0x23, true),
		(KeyCode.Home, 0x24, true),
		(KeyCode.Left, 0x25, true),
		(KeyCode.Up, 0x26, true),
		(KeyCode.Right, 0x27, true),
		(KeyCode.Down, 0x28, true),
		(KeyCode.Insert, 0x2D, true),
		(KeyCode.Delete, 0x2E, true),
	];

	/// <summary>Reads the names of the layout of a thread through the primitives.</summary>
	/// <param name="primitives">The calls of the keyboard.</param>
	/// <param name="threadId">
	/// The thread whose layout gives the scan codes; Windows names the keys for the layout of the calling thread,
	/// which has to be that thread.
	/// </param>
	/// <returns>
	/// The names that the layout gives the modifiers and the named keys, which leaves out each key that the layout names
	/// with no text or with the text of another key, so the display profile spells it.
	/// </returns>
	internal static KeyNameProfile Read(KeyboardLayoutPrimitives primitives, uint threadId)
	{
		nint layout = primitives.GetLayout(threadId);

		var modifierNames = new Dictionary<KeyModifiers, string>();
		var keyNames = new Dictionary<KeyCode, string>();
		var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach ((KeyModifiers modifier, uint virtualKey) in s_modifiers)
		{
			if (GetName(primitives, virtualKey, layout, SideBlindFlag) is { } name && taken.Add(name))
				modifierNames[modifier] = name;
		}

		taken.Clear();

		foreach ((KeyCode key, uint virtualKey, bool isExtended) in s_keys)
		{
			if (GetName(primitives, virtualKey, layout, isExtended ? ExtendedKeyFlag : 0) is { } name && taken.Add(name))
				keyNames[key] = name;
		}

		return new KeyNameProfile(modifierNames, keyNames);
	}

	private static string? GetName(KeyboardLayoutPrimitives primitives, uint virtualKey, nint layout, int extraFlags)
	{
		uint scanCode = primitives.GetScanCode(virtualKey, layout);

		if (scanCode == 0)
			return null;

		// MapVirtualKeyEx sets 0xE0 in the high byte of the scan code of an extended key it knows apart.
		int flags = ((int)(scanCode & 0xFF) << ScanCodeShift) | ((scanCode & 0xFF00) == 0 ? 0 : ExtendedKeyFlag) | extraFlags;

		return primitives.GetKeyName(flags)?.Trim() is { Length: > 0 } name ? name : null;
	}
}
