using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that saves an open document as another file.</summary>
/// <param name="ToPath">The file to write.</param>
/// <param name="Path">The document to save.</param>
internal sealed record SaveAsToArguments(
	[property: Description("The full path of the file to write, or a path relative to the open folder. The file must not exist yet.")] string ToPath,

	[property: Description(
		"The full path of an open document, its untitled URI, or a path relative to the open folder. Omit it to use the active document."
	)]
		string? Path = null
);
