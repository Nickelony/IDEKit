using System.Runtime.Versioning;

#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

/// <summary>
/// The calls of the Windows keyboard that read a layout, held as delegates so that a test replaces the operating system
/// with a table.
/// </summary>
/// <param name="GetCurrentThreadId">
/// The identifier of the calling thread, which a source captures on its UI thread.
/// </param>
/// <param name="GetLayout">The handle of the layout of a thread, the calling thread for <c>0</c>.</param>
/// <param name="GetVirtualKey">The virtual key that a layout gives a scan code, or <c>0</c> when it gives none.</param>
/// <param name="GetScanCode">
/// The scan code of a virtual key under a layout, with <c>0xE0</c> in its high byte for an extended key,
/// or <c>0</c> when none.
/// </param>
/// <param name="GetCapLabel">
/// The label of the cap of a virtual key under a layout, or <see langword="null"/> when the key types none.
/// </param>
/// <param name="GetKeyName">
/// The name that the layout of the calling thread gives a key, as <c>GetKeyNameText</c> answers it for a scan code
/// and its flags, or <see langword="null"/> when none.
/// </param>
internal sealed record KeyboardLayoutPrimitives(
	Func<uint> GetCurrentThreadId,
	Func<uint, nint> GetLayout,
	Func<uint, nint, uint> GetVirtualKey,
	Func<uint, nint, uint> GetScanCode,
	Func<uint, uint, nint, string?> GetCapLabel,
	Func<int, string?> GetKeyName
)
{
	/// <summary>The primitives that call the keyboard of the machine; they work on Windows only.</summary>
	[SupportedOSPlatform("windows")]
	internal static KeyboardLayoutPrimitives Windows { get; } =
		new(
			GetCurrentThreadId: static () => KeyboardLayoutInterop.GetCurrentThreadId(),
			GetLayout: static threadId => KeyboardLayoutInterop.GetKeyboardLayout(threadId),
			GetVirtualKey: static (scanCode, layout) => KeyboardLayoutInterop.MapScanCodeToVirtualKey(scanCode, layout),
			GetScanCode: static (virtualKey, layout) => KeyboardLayoutInterop.MapVirtualKeyToScanCode(virtualKey, layout),
			GetCapLabel: static (virtualKey, scanCode, layout) => KeyboardLayoutInterop.GetCapLabel(virtualKey, scanCode, layout),
			GetKeyName: static flags => KeyboardLayoutInterop.GetKeyName(flags)
		);
}
