namespace Nickelony.Toolkit.Theming.Avalonia;

/// <summary>
/// Reports whether the user wants the interface to animate, which the system setting for animation effects decides.
/// </summary>
/// <remarks>
/// <para>
/// An animation that a package or a host runs reads <see cref="AreAnimationsEnabled"/> when it starts and jumps
/// to its end value while it is <see langword="false"/>, as an animation does for a user who turned animation effects
/// off in the accessibility settings of the system.
/// </para>
/// <para>
/// Avalonia exposes no such setting, so Windows reads it from the system
/// each time the property is read, and every other platform answers <see langword="true"/> until the host
/// sets <see cref="AreAnimationsEnabledOverride"/> from a source of its own. A change of the Windows setting
/// while the program runs reaches the next read and raises no event.
/// </para>
/// <para>
/// <see cref="Changed"/> is a static event, so a subscriber that outlives its owner keeps the owner alive:
/// unsubscribe when the owner goes away.
/// </para>
/// </remarks>
public static class MotionPreference
{
	private static bool? s_override;

	/// <summary>
	/// Whether animations should run: the override of the host when it set one; otherwise, the setting of the system.
	/// </summary>
	public static bool AreAnimationsEnabled => s_override ?? ReadSystemSetting();

	/// <summary>
	/// The answer of the host, or <see langword="null"/> to follow the system; setting it raises <see cref="Changed"/>
	/// when the answer changes.
	/// </summary>
	public static bool? AreAnimationsEnabledOverride
	{
		get => s_override;
		set
		{
			bool before = AreAnimationsEnabled;

			s_override = value;

			if (before != AreAnimationsEnabled)
				Changed?.Invoke(sender: null, EventArgs.Empty);
		}
	}

	/// <summary>
	/// Raised on the thread that set <see cref="AreAnimationsEnabledOverride"/>
	/// after <see cref="AreAnimationsEnabled"/> changed.
	/// </summary>
	public static event EventHandler? Changed;

	private static bool ReadSystemSetting() => !OperatingSystem.IsWindows() || MotionPreferenceInterop.ReadClientAreaAnimation();
}
