using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the query command that searches the symbols of the workspace.</summary>
/// <param name="Query">The text to search for.</param>
/// <param name="MaxCount">The most symbols to return.</param>
internal sealed record SearchWorkspaceSymbolsArguments(
	[property: Description(
		"The text to search symbol names for. The language server decides how it matches, which is usually a fuzzy match on the name."
	)]
		string Query,

	[property: Description(
		"The most symbols to return, in the order the language server ranks them. The answer sets truncated when there are more, and total is always the "
			+ "full count. Default 50."
	)]
		int MaxCount = 50
);
