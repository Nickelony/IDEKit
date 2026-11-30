#if AVALONIA
using Nickelony.Toolkit.KeyBindings.Avalonia;
#else
using Nickelony.Toolkit.KeyBindings.Wpf;
#endif

namespace Nickelony.Toolkit.KeyBindings.Testing;

/// <summary>
/// A Windows keyboard that holds layouts as tables, so a test reads a layout and finds its change
/// without the operating system.
/// </summary>
/// <remarks>
/// Each layout maps the scan code of each place of the position set to a virtual key and each virtual key to the label
/// of its cap. A layout starts as US QWERTY and the test overrides the places that differ. A layout also names keys:
/// the test gives a virtual key a scan code and a name, and the name is what <c>GetKeyNameText</c> answers
/// for that scan code under the active layout.
/// </remarks>
internal sealed class FakeWindowsKeyboard
{
	private readonly Dictionary<nint, Dictionary<uint, uint>> _virtualKeys = [];
	private readonly Dictionary<nint, Dictionary<uint, string>> _labels = [];
	private readonly Dictionary<(nint Layout, uint VirtualKey), uint> _namedScanCodes = [];
	private readonly Dictionary<(nint Layout, int Flags), string> _keyNames = [];

	internal FakeWindowsKeyboard(nint activeLayout)
	{
		Active = activeLayout;
		AddUsLayout(activeLayout);
	}

	/// <summary>The thread that the keyboard answers for, which a source captures when it is created.</summary>
	internal uint ThreadId { get; } = 4242;

	/// <summary>The handle of the layout that the thread has now.</summary>
	internal nint Active { get; set; }

	/// <summary>
	/// The number of calls that read a virtual key, which tells a read of a layout from a comparison of handles.
	/// </summary>
	internal int VirtualKeyReads { get; private set; }

	/// <summary>The calls of the keyboard, over the tables.</summary>
	internal KeyboardLayoutPrimitives Primitives =>
		new(
			GetCurrentThreadId: () => ThreadId,
			GetLayout: threadId => threadId == 0 || threadId == ThreadId ? Active : 0,
			GetVirtualKey,
			GetScanCode,
			GetCapLabel,
			GetKeyName
		);

	/// <summary>Adds a layout that starts as US QWERTY.</summary>
	internal FakeWindowsKeyboard AddUsLayout(nint handle)
	{
		var virtualKeys = new Dictionary<uint, uint>();
		var labels = new Dictionary<uint, string>();

		foreach ((int scanCode, KeyCode position) in WindowsKeyTable.s_places)
		{
			uint virtualKey = GetUsVirtualKey(position);

			virtualKeys[(uint)scanCode] = virtualKey;
			labels[virtualKey] = GetUsLabel(position);
		}

		_virtualKeys[handle] = virtualKeys;
		_labels[handle] = labels;

		return this;
	}

	/// <summary>
	/// Gives a place of a layout another virtual key and, for a punctuation key, the label of its cap.
	/// </summary>
	internal FakeWindowsKeyboard SetPlace(nint handle, KeyCode position, uint virtualKey, string? label = null)
	{
		uint scanCode = (uint)WindowsKeyTable.s_places.Single(place => place.Position == position).ScanCode;

		_virtualKeys[handle][scanCode] = virtualKey;

		if (label is not null)
			_labels[handle][virtualKey] = label;

		return this;
	}

	/// <summary>
	/// Names a key under a layout: the virtual key maps to the scan code, as <c>MapVirtualKeyEx</c> reports it, and the
	/// flags of that scan code answer the name. A navigation key reports the scan code of its keypad twin, so the name
	/// is the one of the flags that mark it as extended.
	/// </summary>
	internal FakeWindowsKeyboard SetKeyName(
		nint handle,
		uint virtualKey,
		uint scanCode,
		string name,
		bool isExtended = false,
		bool sideBlind = false
	)
	{
		const int ExtendedKeyFlag = 1 << 24;
		const int SideBlindFlag = 1 << 25;

		int flags = ((int)(scanCode & 0xFF) << 16) | (isExtended || (scanCode & 0xFF00) != 0 ? ExtendedKeyFlag : 0) | (sideBlind ? SideBlindFlag : 0);

		_namedScanCodes[(handle, virtualKey)] = scanCode;
		_keyNames[(handle, flags)] = name;

		return this;
	}

	private string? GetKeyName(int flags) => _keyNames.TryGetValue((Active, flags), out string? name) ? name : null;

	private uint GetVirtualKey(uint scanCode, nint layout)
	{
		VirtualKeyReads++;
		return _virtualKeys.TryGetValue(layout, out Dictionary<uint, uint>? keys) && keys.TryGetValue(scanCode, out uint virtualKey) ? virtualKey : 0;
	}

	private uint GetScanCode(uint virtualKey, nint layout)
	{
		if (_namedScanCodes.TryGetValue((layout, virtualKey), out uint namedScanCode))
			return namedScanCode;

		if (!_virtualKeys.TryGetValue(layout, out Dictionary<uint, uint>? keys))
			return 0;

		foreach ((uint scanCode, uint candidate) in keys)
		{
			if (candidate == virtualKey)
				return scanCode;
		}

		return 0;
	}

	private string? GetCapLabel(uint virtualKey, uint scanCode, nint layout) =>
		_labels.TryGetValue(layout, out Dictionary<uint, string>? labels) && labels.TryGetValue(virtualKey, out string? label) ? label : null;

	/// <summary>
	/// The virtual key that US QWERTY gives a place: a letter or a digit is its character, a punctuation key
	/// an OEM key.
	/// </summary>
	internal static uint GetUsVirtualKey(KeyCode position)
	{
		return position switch
		{
			>= KeyCode.D0 and <= KeyCode.D9 => 0x30u + (uint)(position - KeyCode.D0),
			>= KeyCode.A and <= KeyCode.Z => 0x41u + (uint)(position - KeyCode.A),
			KeyCode.Semicolon => 0xBA,
			KeyCode.Equals => 0xBB,
			KeyCode.Comma => 0xBC,
			KeyCode.Minus => 0xBD,
			KeyCode.Period => 0xBE,
			KeyCode.Slash => 0xBF,
			KeyCode.Grave => 0xC0,
			KeyCode.LeftBracket => 0xDB,
			KeyCode.Backslash => 0xDC,
			KeyCode.RightBracket => 0xDD,
			KeyCode.Apostrophe => 0xDE,
			KeyCode.IntlBackslash => 0xE2,
			_ => throw new ArgumentOutOfRangeException(nameof(position), position, "The position is no place of the position set."),
		};
	}

	private static string GetUsLabel(KeyCode position)
	{
		return position switch
		{
			KeyCode.Semicolon => ";",
			KeyCode.Equals => "=",
			KeyCode.Comma => ",",
			KeyCode.Minus => "-",
			KeyCode.Period => ".",
			KeyCode.Slash => "/",
			KeyCode.Grave => "`",
			KeyCode.LeftBracket => "[",
			KeyCode.Backslash => "\\",
			KeyCode.RightBracket => "]",
			KeyCode.Apostrophe => "'",
			KeyCode.IntlBackslash => "\\",
			_ => ((char)('A' + (position - KeyCode.A))).ToString(),
		};
	}
}
