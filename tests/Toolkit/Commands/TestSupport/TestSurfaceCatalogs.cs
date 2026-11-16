namespace Nickelony.Toolkit.Commands.Testing;

/// <summary>
/// Builds the commands of the surface tests: a command that records its runs and a catalog with a placement
/// for each kind of entry.
/// </summary>
internal static class TestSurfaceCatalogs
{
	internal static CommandDescriptor Action(string id, string title, List<string>? runs = null)
	{
		return CommandDescriptor
			.CreateWithoutResult(
				id,
				CommandKind.Action,

				(_, _) =>
				{
					runs?.Add(id);
					return Task.CompletedTask;
				}
			)
			.WithTitle(title);
	}

	/// <summary>
	/// A File menu with a separator before Save and a submenu, an Edit menu, and a toolbar, listed in that order.
	/// </summary>
	internal static CommandCatalog Create(List<string> runs, Func<string?>? saveAvailability = null, Func<bool>? wordWrap = null)
	{
		CommandDescriptor save = Action("file.save", "Save", runs).WithMenuPlacement("File", beginsGroup: true).WithAccessKey('S');

		if (saveAvailability is not null)
			save = save.WithAvailability(saveAvailability);

		CommandDescriptor wrap = Action("view.wordWrap", "Word wrap", runs).WithMenuPlacement("Edit").WithChecked(wordWrap ?? (() => false));

		return new CommandCatalog([
			Action("file.new", "New", runs).WithMenuPlacement("File").WithAccessKey('N').WithToolbarPlacement("Main").WithIcon("new"),
			Action("file.openRecent", "Reopen last", runs).WithMenuPlacement("File/Recent"),
			save.WithToolbarPlacement("Main"),
			Action("edit.undo", "Undo", runs).WithMenuPlacement("Edit").WithToolbarPlacement("Main", beginsGroup: true),
			wrap,
			Action("hidden.command", "Hidden", runs),
		]);
	}
}
