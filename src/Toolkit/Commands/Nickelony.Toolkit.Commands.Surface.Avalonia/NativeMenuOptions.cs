using Avalonia.Input;
using Avalonia.Media.Imaging;

namespace Nickelony.Toolkit.Commands.Surface.Avalonia;

/// <summary>
/// Carries the choices of <see cref="NativeMenuEmitter"/>: the key gesture and the icon of a command.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression.
/// </remarks>
public sealed record NativeMenuOptions
{
	/// <summary>The options with the default of every option.</summary>
	public static NativeMenuOptions Default { get; } = new();

	/// <summary>
	/// Returns the key gesture a native item shows for a command from its id,
	/// or <see langword="null"/> to show none; the default shows none.
	/// </summary>
	/// <remarks>
	/// A native item shows the gesture the platform draws, such as <c>⌘S</c> on macOS, and not the display text
	/// of the host's key bindings, so a host that wants a shortcut beside the item maps the first chord of the command
	/// to a gesture here. The function runs on the UI thread each time the surface refreshes.
	/// </remarks>
	public Func<string, KeyGesture?>? GetGesture { get; init; }

	/// <summary>
	/// Creates the icon of a command from its icon key, or <see langword="null"/> to show none; the default shows none.
	/// </summary>
	public Func<string, Bitmap?>? CreateIcon { get; init; }
}
