using System.Runtime.InteropServices;
using System.Runtime.Versioning;

#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

/// <summary>
/// Calls the keyboard of Windows for the layout of a thread: the virtual key and the scan code of a place,
/// the label of a cap, and the name of a key.
/// </summary>
/// <remarks>
/// A call that fails or finds no library answers nothing, because a layout that cannot be read leaves each place
/// positional and no press ever fails for the layout.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class KeyboardLayoutInterop
{
	// MapVirtualKeyEx: scan code to virtual key and the other way, both with the extended-key variant, which sets 0xE0 in the high byte of a scan code.
	private const uint MapVirtualKeyToScanCodeEx = 4;
	private const uint MapScanCodeToVirtualKeyEx = 3;

	// ToUnicodeEx: bit 2 asks the call to leave the keyboard state alone, so a dead key leaves no accent behind.
	private const uint KeepKeyboardState = 4;

	private const int LabelBufferLength = 8;

	private const int KeyNameBufferLength = 64;

	internal static uint GetCurrentThreadId() => GetCurrentThreadIdNative();

	internal static nint GetKeyboardLayout(uint threadId)
	{
		try
		{
			return GetKeyboardLayoutNative(threadId);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return 0;
		}
	}

	internal static uint MapScanCodeToVirtualKey(uint scanCode, nint layout)
	{
		try
		{
			return MapVirtualKeyExNative(scanCode, MapScanCodeToVirtualKeyEx, layout);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return 0;
		}
	}

	internal static uint MapVirtualKeyToScanCode(uint virtualKey, nint layout)
	{
		try
		{
			return MapVirtualKeyExNative(virtualKey, MapVirtualKeyToScanCodeEx, layout);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return 0;
		}
	}

	/// <summary>
	/// Reads the character that a key types on its own under a layout, in upper case, which is the label of its cap.
	/// </summary>
	/// <returns>The label, or <see langword="null"/> when the key types no printable character.</returns>
	/// <remarks>
	/// A dead key answers a negative count and leaves its accent in the buffer, which is the label of its cap.
	/// </remarks>
	internal static string? GetCapLabel(uint virtualKey, uint scanCode, nint layout)
	{
		try
		{
			char[] buffer = new char[LabelBufferLength];

			int count = ToUnicodeEx(
				virtualKey,
				scanCode,
				keyState: new byte[256],
				buffer,
				bufferLength: buffer.Length,
				flags: KeepKeyboardState,
				layout
			);

			if (count == 0)
				return null;

			string label = new string(buffer, 0, count < 0 ? 1 : Math.Min(count, buffer.Length)).ToUpperInvariant();

			return label.Any(char.IsControl) ? null : label;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}
	}

	/// <summary>Reads the name that the layout of the calling thread gives a key.</summary>
	/// <param name="flags">The scan code in bits 16 to 23, the extended-key flag in bit 24, and the side-blind flag in bit 25.</param>
	/// <returns>The name, or <see langword="null"/> when the layout names the key with no text.</returns>
	internal static string? GetKeyName(int flags)
	{
		try
		{
			char[] buffer = new char[KeyNameBufferLength];
			int count = GetKeyNameTextNative(flags, buffer, buffer.Length);

			return count > 0 ? new string(buffer, 0, Math.Min(count, buffer.Length)) : null;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}
	}

	[DllImport("kernel32.dll", EntryPoint = "GetCurrentThreadId")]
	private static extern uint GetCurrentThreadIdNative();

	[DllImport("user32.dll", EntryPoint = "GetKeyboardLayout")]
	private static extern nint GetKeyboardLayoutNative(uint threadId);

	[DllImport("user32.dll", EntryPoint = "MapVirtualKeyExW")]
	private static extern uint MapVirtualKeyExNative(uint code, uint mapType, nint layout);

	[DllImport("user32.dll", EntryPoint = "GetKeyNameTextW", CharSet = CharSet.Unicode)]
	private static extern int GetKeyNameTextNative(int flags, [Out] char[] buffer, int bufferLength);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int ToUnicodeEx(
		uint virtualKey,
		uint scanCode,
		byte[] keyState,
		[Out] char[] buffer,
		int bufferLength,
		uint flags,
		nint layout
	);
}
