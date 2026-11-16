using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>
/// Groups the optional host hooks that translate or decorate what a <see cref="CommandSurface"/> shows.
/// </summary>
/// <remarks>
/// A hook runs on the thread that builds or refreshes the surface, once per entry on each pass, so a language switch
/// and a rebound key show up when the host calls <see cref="CommandSurface.Refresh"/>.
/// </remarks>
public sealed class CommandSurfaceHooks
{
	/// <summary>
	/// Returns the text a command shows, or <see langword="null"/> to show the title of the descriptor.
	/// </summary>
	/// <remarks>
	/// A text that is <see langword="null"/> or empty shows <see cref="CommandDescriptor.GetContextTitle"/>,
	/// then <see cref="CommandDescriptor.Title"/> and, without one, <see cref="CommandDescriptor.Id"/>.
	/// A host that translates a command with a context title reads the English text
	/// from <see cref="CommandDescriptor.GetContextTitle"/> here.
	/// </remarks>
	public Func<CommandDescriptor, string?>? GetTitle { get; init; }

	/// <summary>Returns the shortcut of a command as display text, or <see langword="null"/> to show none.</summary>
	/// <remarks>
	/// A host that owns key bindings passes the display text of its key
	/// binding service here, and calls <see cref="CommandSurface.Refresh"/> when the bindings change.
	/// </remarks>
	public Func<CommandDescriptor, string?>? GetShortcutText { get; init; }

	/// <summary>
	/// Returns the header of a menu from its path, or <see langword="null"/> to show the last name of the path.
	/// </summary>
	public Func<string, string?>? GetMenuTitle { get; init; }

	/// <summary>
	/// Returns the access key of a menu from its path, or <see langword="null"/> when the menu has none.
	/// </summary>
	public Func<string, char?>? GetMenuAccessKey { get; init; }
}
