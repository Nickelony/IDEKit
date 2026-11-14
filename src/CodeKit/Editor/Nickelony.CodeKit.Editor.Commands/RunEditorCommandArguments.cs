using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the command that runs an editor command by its id.</summary>
/// <param name="Id">The id of the editor command.</param>
internal sealed record RunEditorCommandArguments(
	[property: Description("The id of the editor command to run, as the application names it.")] string Id
);
