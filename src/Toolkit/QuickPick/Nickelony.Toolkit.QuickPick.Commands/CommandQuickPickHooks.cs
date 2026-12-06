using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands;

/// <summary>
/// Groups the optional host hooks that translate or decorate what a <see cref="CommandQuickPickProvider"/> shows
/// for a command.
/// </summary>
/// <remarks>
/// Every hook takes the descriptor of the command and runs once per listed command on every listing, on the dispatcher
/// thread of the controller, so a language switch and a rebound key show up the next time the palette lists.
/// A hook that throws shows the text of the descriptor for that command, and the provider reports the exception
/// through its <c>reportFault</c>.
/// </remarks>
public sealed class CommandQuickPickHooks
{
	/// <summary>
	/// Returns the text a command shows as its label, or <see langword="null"/> to show the title of the descriptor.
	/// </summary>
	/// <remarks>
	/// A host that translates its titles passes its lookup here, and one that translates
	/// a command with a context title reads the English text from <see cref="CommandDescriptor.GetContextTitle"/>.
	/// A text that is <see langword="null"/> or whitespace-only shows the context title,
	/// then <see cref="CommandDescriptor.Title"/> and, without one, <see cref="CommandDescriptor.Id"/>.
	/// </remarks>
	public Func<CommandDescriptor, string?>? GetTitle { get; init; }

	/// <summary>
	/// Returns the text a command shows beside its label, or <see langword="null"/> to show the category
	/// of the descriptor.
	/// </summary>
	/// <remarks>
	/// A text that is <see langword="null"/> or whitespace-only shows <see cref="CommandDescriptor.Category"/>.
	/// The icon key of the row stays that category, so a translation does not change the icon.
	/// </remarks>
	public Func<CommandDescriptor, string?>? GetCategory { get; init; }

	/// <summary>Returns the shortcut of a command as display text, or <see langword="null"/> to show none.</summary>
	/// <remarks>
	/// A text that is <see langword="null"/> or empty shows no shortcut for that command.
	/// </remarks>
	public Func<CommandDescriptor, string?>? GetShortcutText { get; init; }
}
