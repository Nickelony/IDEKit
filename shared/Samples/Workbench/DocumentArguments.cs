using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of a command that acts on one open document.</summary>
/// <param name="Path">The document to act on.</param>
internal sealed record DocumentArguments(
	[property: Description(
		"The full path of an open document, its untitled URI, or a path relative to the open folder. Omit it to use the active document."
	)]
		string? Path = null
);
