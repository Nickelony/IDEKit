using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that shows a file in a tab.</summary>
/// <param name="Path">The file to show. A relative path is taken from the open folder.</param>
/// <param name="Preview">
/// Whether a new tab is the preview tab of the active group, which the next preview replaces.
/// </param>
internal sealed record OpenFileArguments(
	[property: Description("The file to open, as a path.")] string Path,

	[property: Description(
		"Open the file in the preview tab of the active group, which the next preview replaces, as a click in the explorer does. Omit it to keep the tab open."
	)]
		bool Preview = false
);
