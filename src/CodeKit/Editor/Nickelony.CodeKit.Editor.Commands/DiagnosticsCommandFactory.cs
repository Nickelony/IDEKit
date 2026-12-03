using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// Creates the queries that read the diagnostics of one document and of the workspace from the hooks of the host.
/// </summary>
internal sealed class DiagnosticsCommandFactory(EditorPathResolver paths, EditorCommandHooks hooks)
{
	private const string GetDiagnostics = "editor.getDiagnostics";
	private const string GetWorkspaceDiagnostics = "editor.getWorkspaceDiagnostics";

	internal IEnumerable<CommandDescriptor> Create()
	{
		if (hooks.GetDiagnosticsAsync is { } getDiagnosticsAsync)
		{
			yield return CommandDescriptor
				.Create<GetDiagnosticsArguments, DocumentDiagnosticsReading>(
					GetDiagnostics,
					CommandKind.Query,
					(arguments, _, cancellationToken) => ReadDocumentAsync(getDiagnosticsAsync, arguments, cancellationToken)
				)
				.WithTitle("Read diagnostics")
				.WithCategory("Editor")
				.WithDescription(
					"Reads the diagnostics of a document, open or not, in document order with the range each one covers. Call it after an edit to check the "
						+ "result: the answer names the version of the document that the diagnostics were computed for, so compare it with the version that "
						+ "editor.getContext or editor.proposeChange reported after your edit, or that the edit command of the application did, and read again while it "
						+ "is older, because an empty list before the analysis has finished reads the same as one after it. A document that "
						+ "is not open reports only what the language server analyzed of the files, and the version is absent when the application does not number "
						+ "the document. The answer is read-only. Lines and characters are zero-based, characters count UTF-16 code units, and the end of a range is "
						+ "exclusive."
				);
		}

		if (hooks.GetWorkspaceDiagnosticsAsync is { } getWorkspaceDiagnosticsAsync)
		{
			yield return CommandDescriptor
				.Create<GetWorkspaceDiagnosticsArguments, WorkspaceDiagnosticsReading>(
					GetWorkspaceDiagnostics,
					CommandKind.Query,
					(arguments, _, cancellationToken) => ReadWorkspaceAsync(getWorkspaceDiagnosticsAsync, arguments, cancellationToken)
				)
				.WithTitle("Read workspace diagnostics")
				.WithCategory("Editor")
				.WithDescription(
					"Reads the diagnostics of every document that has some, open or not, grouped by document in path order. Call it to find the problems of the "
						+ "whole workspace, then read one document for its version. A document without a diagnostic is not listed, and a file the language server has "
						+ "not analyzed is not either. The answer is read-only. Lines and characters are zero-based, characters count UTF-16 code units, and the end "
						+ "of a range is exclusive."
				);
		}
	}

	private async Task<DocumentDiagnosticsReading> ReadDocumentAsync(
		Func<DocumentUri, CancellationToken, Task<DocumentDiagnostics?>> getDiagnosticsAsync,
		GetDiagnosticsArguments arguments,
		CancellationToken cancellationToken
	)
	{
		CommandArgumentValidation.ValidateNonNegative(arguments.MaxCount, "maxCount");

		DocumentUri uri = paths.ResolveUri(arguments.Path);

		DocumentDiagnostics diagnostics =
			await getDiagnosticsAsync(uri, cancellationToken).ConfigureAwait(true)
			?? throw new CommandUnavailableException($"{EditorPathResolver.PathOf(uri)} has no diagnostics to read.");

		return ToReading(diagnostics, arguments.MaxCount);
	}

	private async Task<WorkspaceDiagnosticsReading> ReadWorkspaceAsync(
		Func<CancellationToken, Task<IReadOnlyList<DocumentDiagnostics>>> getWorkspaceDiagnosticsAsync,
		GetWorkspaceDiagnosticsArguments arguments,
		CancellationToken cancellationToken
	)
	{
		CommandArgumentValidation.ValidateNonNegative(arguments.MaxCount, "maxCount");

		IReadOnlyList<DocumentDiagnostics> all = await getWorkspaceDiagnosticsAsync(cancellationToken).ConfigureAwait(true);

		DocumentDiagnostics[] listed =
		[
			.. paths
				.WhereReachable(all.Where(document => document.Diagnostics.Count > 0), document => document.DocumentUri)
				.OrderBy(document => EditorPathResolver.PathOf(document.DocumentUri), StringComparer.Ordinal),
		];

		int budget = arguments.MaxCount;
		int totalDiagnostics = listed.Sum(document => document.Diagnostics.Count);

		List<DocumentDiagnosticsReading> files = [];

		foreach (DocumentDiagnostics document in listed)
		{
			if (budget == 0)
				break;

			DocumentDiagnosticsReading reading = ToReading(document, budget);

			files.Add(reading);
			budget -= reading.Diagnostics.Count;
		}

		return new WorkspaceDiagnosticsReading(
			TotalFiles: listed.Length,
			totalDiagnostics,
			Truncated: files.Sum(file => file.Diagnostics.Count) < totalDiagnostics,
			files
		);
	}

	private static DocumentDiagnosticsReading ToReading(DocumentDiagnostics document, int maxCount)
	{
		ContextDiagnostic[] ordered =
		[
			.. document.Diagnostics.OrderBy(diagnostic => diagnostic.Range.Start).ThenBy(diagnostic => diagnostic.Range.End),
		];

		return new DocumentDiagnosticsReading(
			Path: EditorPathResolver.PathOf(document.DocumentUri),
			IsOpen: document.IsOpen,
			Version: document.Version,
			Total: ordered.Length,
			Truncated: ordered.Length > maxCount,
			Diagnostics: [.. ordered.Take(maxCount)]
		);
	}
}
