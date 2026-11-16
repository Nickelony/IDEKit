#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

/// <summary>
/// The tables of the Windows keyboard: the place that a scan code of the main block names, and the key that a virtual
/// key stands for.
/// </summary>
/// <remarks>
/// The scan codes are those of set 1, which every keyboard reports for the same place whatever its layout, so the table
/// reads a place off a press and lists the places that a layout has to answer for. Avalonia has no <c>KeyInterop</c>,
/// so the table of virtual keys serves the adapters.
/// </remarks>
internal static class WindowsKeyTable
{
	/// <summary>
	/// The extra key of a 102-key or 105-key keyboard, which the main block of a 101-key keyboard lacks.
	/// </summary>
	private const int IntlBackslashScanCode = 0x56;

	/// <summary>Each place of the position set with its scan code.</summary>
	/// <remarks>
	/// The scan codes <c>0x73</c> and <c>0x7D</c>, the keys of the Brazilian and the Japanese layout
	/// that no US key has, are no place of the set.
	/// </remarks>
	internal static readonly (int ScanCode, KeyCode Position)[] s_places =
	[
		(0x02, KeyCode.D1),
		(0x03, KeyCode.D2),
		(0x04, KeyCode.D3),
		(0x05, KeyCode.D4),
		(0x06, KeyCode.D5),
		(0x07, KeyCode.D6),
		(0x08, KeyCode.D7),
		(0x09, KeyCode.D8),
		(0x0A, KeyCode.D9),
		(0x0B, KeyCode.D0),
		(0x0C, KeyCode.Minus),
		(0x0D, KeyCode.Equals),
		(0x10, KeyCode.Q),
		(0x11, KeyCode.W),
		(0x12, KeyCode.E),
		(0x13, KeyCode.R),
		(0x14, KeyCode.T),
		(0x15, KeyCode.Y),
		(0x16, KeyCode.U),
		(0x17, KeyCode.I),
		(0x18, KeyCode.O),
		(0x19, KeyCode.P),
		(0x1A, KeyCode.LeftBracket),
		(0x1B, KeyCode.RightBracket),
		(0x1E, KeyCode.A),
		(0x1F, KeyCode.S),
		(0x20, KeyCode.D),
		(0x21, KeyCode.F),
		(0x22, KeyCode.G),
		(0x23, KeyCode.H),
		(0x24, KeyCode.J),
		(0x25, KeyCode.K),
		(0x26, KeyCode.L),
		(0x27, KeyCode.Semicolon),
		(0x28, KeyCode.Apostrophe),
		(0x29, KeyCode.Grave),
		(0x2B, KeyCode.Backslash),
		(0x2C, KeyCode.Z),
		(0x2D, KeyCode.X),
		(0x2E, KeyCode.C),
		(0x2F, KeyCode.V),
		(0x30, KeyCode.B),
		(0x31, KeyCode.N),
		(0x32, KeyCode.M),
		(0x33, KeyCode.Comma),
		(0x34, KeyCode.Period),
		(0x35, KeyCode.Slash),
		(IntlBackslashScanCode, KeyCode.IntlBackslash),
	];

	/// <summary>Finds the place that a scan code of the main block names.</summary>
	/// <param name="scanCode">The scan code of a press, without the prefix of an extended key.</param>
	/// <returns>The place, or <see langword="null"/> for a scan code that names no place of the position set.</returns>
	internal static KeyCode? GetPosition(int scanCode)
	{
		foreach ((int code, KeyCode position) in s_places)
		{
			if (code == scanCode)
				return position;
		}

		return null;
	}

	/// <summary>Finds the key that a virtual key stands for.</summary>
	/// <param name="virtualKey">The virtual key that a layout gives a place.</param>
	/// <returns>
	/// The key, or <see langword="null"/> for a virtual key that no place of the position set holds on a layout.
	/// </returns>
	/// <remarks>
	/// A letter and a main-row digit are their own virtual keys. Each other virtual key is the OEM
	/// key that the platform names by the US character of its place, so the key that a UK layout gives the grave place
	/// is <see cref="KeyCode.Oem8"/>.
	/// </remarks>
	internal static KeyCode? GetKey(int virtualKey)
	{
		return virtualKey switch
		{
			>= 0x30 and <= 0x39 => KeyCode.D0 + (virtualKey - 0x30),
			>= 0x41 and <= 0x5A => KeyCode.A + (virtualKey - 0x41),
			0xBA => KeyCode.Semicolon,
			0xBB => KeyCode.Equals,
			0xBC => KeyCode.Comma,
			0xBD => KeyCode.Minus,
			0xBE => KeyCode.Period,
			0xBF => KeyCode.Slash,
			0xC0 => KeyCode.Grave,
			0xC1 => KeyCode.AbntC1,
			0xC2 => KeyCode.AbntC2,
			0xDB => KeyCode.LeftBracket,
			0xDC => KeyCode.Backslash,
			0xDD => KeyCode.RightBracket,
			0xDE => KeyCode.Apostrophe,
			0xDF => KeyCode.Oem8,
			0xE2 => KeyCode.IntlBackslash,
			_ => null,
		};
	}
}
