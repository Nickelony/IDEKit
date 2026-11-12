using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the query command that reads the diagnostics of every document that has some.</summary>
/// <param name="MaxCount">The most diagnostics to return in all.</param>
internal sealed record GetWorkspaceDiagnosticsArguments(
	[property: Description(
		"The most diagnostics to return in all, files in path order and each file in document order. The answer sets truncated when there are more, and "
			+ "totalDiagnostics is always the full count. Default 200."
	)]
		int MaxCount = 200
);
