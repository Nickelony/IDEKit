using System.ComponentModel;
using System.Windows;

namespace Nickelony.Toolkit.Theming.Wpf;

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
/// <see cref="Changed"/> is a static event, so a subscriber that outlives its owner keeps the owner alive:
/// unsubscribe when the owner goes away.
/// </para>
/// </remarks>
public static class MotionPreference
{
	static MotionPreference() => SystemParameters.StaticPropertyChanged += HandleSystemParameterChanged;

	/// <summary>
	/// Raised after <see cref="AreAnimationsEnabled"/> changed, on the thread that received the change
	/// of the system setting.
	/// </summary>
	public static event EventHandler? Changed;

	/// <summary>
	/// Whether the system asks for animations, which is <see langword="false"/> while the user turned animation
	/// effects off.
	/// </summary>
	public static bool AreAnimationsEnabled => SystemParameters.ClientAreaAnimation;

	internal static void HandleSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is not (nameof(SystemParameters.ClientAreaAnimation) or null or ""))
			return;

		Changed?.Invoke(sender: null, EventArgs.Empty);
	}
}
