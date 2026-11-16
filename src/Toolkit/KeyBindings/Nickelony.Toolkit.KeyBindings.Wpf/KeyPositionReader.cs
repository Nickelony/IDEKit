using System.Windows.Input;
using System.Windows.Interop;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>Finds the place of the keyboard that a WPF key event names, from the scan code of the press.</summary>
/// <remarks>
/// WPF reports the virtual key and no scan code, so the reader takes the scan code from the keyboard message that WPF
/// is routing and, for an event that code synthesized or that follows no key message, derives it from the virtual
/// key under the layout of the calling thread. No key of the position set is an extended key, so a scan code
/// with the extended prefix names no place.
/// </remarks>
internal static class KeyPositionReader
{
	private const int WmKeyDown = 0x0100;
	private const int WmKeyUp = 0x0101;
	private const int WmSysKeyDown = 0x0104;
	private const int WmSysKeyUp = 0x0105;

	// The virtual key that Windows puts in the message of a key that an input method processed.
	private const int VirtualKeyProcessKey = 0xE5;

	private const int ScanCodeMask = 0xFF;
	private const int ExtendedPrefixMask = 0xFF00;

	/// <summary>Finds the place of the key of an event.</summary>
	/// <param name="key">
	/// The key that the press is of: the key of the event, or the key an input method or a dead key processed.
	/// </param>
	/// <param name="message">
	/// The keyboard message that WPF is routing, which is the default value outside the handling of a key message.
	/// </param>
	/// <param name="primitives">The calls of the keyboard, which supply the scan code when no message does.</param>
	/// <returns>The place, or <see langword="null"/> when the key sits at no place of the position set.</returns>
	internal static KeyCode? GetPosition(Key key, MSG message, KeyboardLayoutPrimitives primitives)
	{
		int virtualKey = KeyInterop.VirtualKeyFromKey(key);

		if (virtualKey == 0)
			return null;

		uint lParam = (uint)message.lParam.ToInt64();

		(int scanCode, bool isExtended) = IsMessageOfKey(message, virtualKey)
			? ((int)((lParam >> 16) & ScanCodeMask), (lParam & (1u << 24)) != 0)
			: ReadFromLayout(virtualKey, primitives);

		return isExtended || scanCode == 0 ? null : WindowsKeyTable.GetPosition(scanCode);
	}

	// A message that WPF routes is the press of the key when it is a key message whose virtual key is the key of the event, or the processing key of an
	// input method, which stands for whatever key the input method took.
	private static bool IsMessageOfKey(MSG message, int virtualKey)
	{
		bool isKeyMessage = message.message is WmKeyDown or WmKeyUp or WmSysKeyDown or WmSysKeyUp;
		long wParam = message.wParam.ToInt64();

		return isKeyMessage && (wParam == virtualKey || wParam == VirtualKeyProcessKey);
	}

	private static (int ScanCode, bool IsExtended) ReadFromLayout(int virtualKey, KeyboardLayoutPrimitives primitives)
	{
		uint scanCode = primitives.GetScanCode((uint)virtualKey, primitives.GetLayout(0));
		return ((int)(scanCode & ScanCodeMask), (scanCode & ExtendedPrefixMask) != 0);
	}
}
