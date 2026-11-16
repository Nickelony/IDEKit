using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.Theming.Avalonia;

/// <summary>Reads the Windows setting for animation effects, which Avalonia does not expose.</summary>
internal static class MotionPreferenceInterop
{
	private const uint GetClientAreaAnimation = 0x1042;

	/// <summary>
	/// Reads whether the user left animation effects on; the answer is <see langword="true"/> when the system
	/// cannot say.
	/// </summary>
	internal static bool ReadClientAreaAnimation()
	{
		int enabled = 1;
		return !SystemParametersInfo(action: GetClientAreaAnimation, parameter: 0, value: ref enabled, flags: 0) || enabled != 0;
	}

	[DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint flags);
}
