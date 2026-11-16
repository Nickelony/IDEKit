using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that lists the references of the symbol at the caret.</summary>
/// <param name="Path">The document whose caret names the symbol.</param>
/// <param name="MaxCount">The most references to return.</param>
internal sealed record FindReferencesArguments(
	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to use the active document.")]
		string? Path = null,

	[property: Description(
		"The most references to return, in list order. The answer sets truncated when there are more, and total is always the full count. Default 200."
	)]
		int MaxCount = 200
);
