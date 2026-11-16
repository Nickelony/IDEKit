using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>
/// One command of the sample as a menu lists it: the descriptor that every surface runs, and where and how the menu
/// shows it.
/// </summary>
/// <param name="Descriptor">
/// The command in the catalog, whose title and category the menu, the palette and the key bindings window read.
/// </param>
/// <param name="Caption">The text of the menu item, with an underscore before its access key.</param>
/// <param name="Menu">
/// The name of the menu that lists the command; the menus appear in the order their first command does.
/// </param>
/// <param name="BeginsGroup">Whether a separator comes before the command in its menu.</param>
/// <param name="RunsAnywhere">
/// Whether its shortcut runs it wherever the focus is, such as in the explorer, and not only in an editor.
/// </param>
internal sealed record SampleCommand(CommandDescriptor Descriptor, string Caption, string Menu, bool BeginsGroup = false, bool RunsAnywhere = false)
{
	/// <summary>The identifier the key bindings, the menus and the palette name the command by.</summary>
	internal string Id => Descriptor.Id;
}
