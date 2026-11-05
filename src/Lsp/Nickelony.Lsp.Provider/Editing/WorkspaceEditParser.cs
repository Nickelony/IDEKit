using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Converts an LSP <c>WorkspaceEdit</c> payload into the shared <see cref="WorkspaceEdit"/> model.</summary>
/// <remarks>
/// <para>
/// The rules are protocol-level, not language-specific: LSP defines <c>changes</c> and <c>documentChanges</c> as alternative representations
/// of the same edit set, so <c>documentChanges</c> takes precedence; a list that yields no usable edit falls back to a populated <c>changes</c> map
/// instead of discarding the edit. An unresolvable URI or an unsupported resource operation fails the whole response closed, because a partial rename
/// must not be produced from a target that cannot be represented.
/// </para>
/// <para>
/// Individual text edits that cannot be mapped to a document range, or whose <c>newText</c> is missing, are skipped rather than approximated:
/// a malformed payload must not silently turn into a deletion.
/// </para>
/// <para>
/// A <c>documentChanges</c> entry that states the version of its document, as the server numbered the texts
/// the provider synchronized, becomes the host's version of that text, so <see cref="TextDocumentEdit.Version"/> is in the host's numbering.
/// An entry whose version is <see langword="null"/>, whose document the provider does not track, or whose document the host
/// never numbered states none. A version that the host numbered the document for but the provider cannot map, because the text had no host version
/// or the record of it is gone, stays a stated version that matches no text, so the applier refuses the edit instead of planning it unchecked.
/// Entries of one document that state different versions keep the lowest, because they cannot all address the text the document holds.
/// </para>
/// </remarks>
internal static class WorkspaceEditParser
{
	/// <summary>Parses a workspace edit from a server response.</summary>
	/// <param name="response">The workspace edit response payload, or <see langword="null"/> when unavailable.</param>
	/// <param name="pathComparison">The comparison that decides whether two edited paths are one document.</param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for no logging.</param>
	/// <param name="hostVersionOf">
	/// Maps a document path and the version the server states for it to the host's version of that text, to <see cref="long.MinValue"/> when the host
	/// numbers the document but not that text, or to <see langword="null"/> when the document has no host versions;
	/// <see langword="null"/> itself states no version.
	/// </param>
	/// <param name="authority">What a document URI with a remote authority becomes, where the edit fails closed when the URI is rejected.</param>
	/// <param name="maxLoggedTextCharacters">The most characters of server text one log line carries, or <see langword="null"/> for no cut.</param>
	/// <returns>
	/// The parsed workspace edit, or <see langword="null"/> when no valid edits are present or the response contains an unsupported resource
	/// operation or an unresolvable URI.
	/// </returns>
	internal static WorkspaceEdit? Parse(
		WorkspaceEditPayload? response,
		LocalPathComparisonPolicy pathComparison,
		ILogger? logger = null,
		Func<string, int, long?>? hostVersionOf = null,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null
	)
	{
		if (response is null)
			return null;

		var editsByFile = new Dictionary<string, List<TextEdit>>(pathComparison.Comparer);
		var statedVersions = new Dictionary<string, int>(pathComparison.Comparer);

		// documentChanges takes precedence; it fails closed for resource operations and unresolvable URIs.
		if (
			response.Value.DocumentChanges is not null
			&& !ParseDocumentChanges(
				documentChanges: response.Value.DocumentChanges,
				editsByFile,
				statedVersions,
				logger,
				authority,
				maxLoggedTextCharacters
			)
		)
		{
			return null;
		}

		// A documentChanges list that produced no usable edit - because it is absent, empty, or every
		// edit was skipped - is treated as absent so it cannot silently discard a populated changes map.
		if (
			!HasUsableEdit(editsByFile)
			&& (
				!ParseChangeMap(changes: response.Value.Changes, editsByFile, logger, authority, maxLoggedTextCharacters)
				|| !HasUsableEdit(editsByFile)
			)
		)
		{
			return null;
		}

		var documentEdits = new List<TextDocumentEdit>(editsByFile.Count);

		foreach ((string filePath, List<TextEdit> textEdits) in editsByFile)
		{
			if (textEdits.Count == 0)
				continue;

			documentEdits.Add(new TextDocumentEdit(filePath, textEdits) { Version = GetHostVersion(hostVersionOf, filePath, statedVersions) });
		}

		return documentEdits.Count == 0 ? null : new WorkspaceEdit(documentEdits);
	}

	/// <summary>Converts the convertible edits of a protocol text-edit list, such as a formatting response.</summary>
	/// <param name="edits">The protocol edits to convert, or <see langword="null"/> when unavailable.</param>
	/// <returns>The converted edits in response order, or an empty list when none are present.</returns>
	internal static IReadOnlyList<TextEdit> ParseTextEdits(IReadOnlyList<TextEditPayload>? edits)
	{
		var textEdits = new List<TextEdit>(edits?.Count ?? 0);

		AppendTextEdits(edits, textEdits);
		return textEdits;
	}

	/// <summary>Appends the convertible edits from <paramref name="edits"/> to <paramref name="textEdits"/>.</summary>
	/// <param name="edits">The protocol edits to convert, or <see langword="null"/> when unavailable.</param>
	/// <param name="textEdits">The destination list that receives the converted edits.</param>
	private static void AppendTextEdits(IReadOnlyList<TextEditPayload>? edits, List<TextEdit> textEdits)
	{
		if (edits is null)
			return;

		for (int i = 0; i < edits.Count; i++)
		{
			if (TryParseTextEdit(edits[i], out TextEdit? textEdit))
				textEdits.Add(textEdit);
		}
	}

	private static bool HasUsableEdit(Dictionary<string, List<TextEdit>> editsByFile)
	{
		foreach (List<TextEdit> textEdits in editsByFile.Values)
		{
			if (textEdits.Count > 0)
				return true;
		}

		return false;
	}

	private static bool ParseChangeMap(
		IReadOnlyDictionary<string, IReadOnlyList<TextEditPayload>?>? changes,
		Dictionary<string, List<TextEdit>> editsByFile,
		ILogger? logger,
		FileUriAuthorityPolicy authority,
		int? maxLoggedTextCharacters
	)
	{
		// A null map is an absent representation, not a failure.
		if (changes is null)
			return true;

		foreach ((string uri, IReadOnlyList<TextEditPayload>? edits) in changes)
		{
			if (!FileUriConversion.TryGetPath(uri, authority, out string filePath))
			{
				logger?.LogWarning(
					"Ignoring workspace edit because a change-map URI could not be resolved to a local file path (uri: '{Uri}').",
					LoggedServerText.Cut(uri, maxLoggedTextCharacters)
				);

				return false; // Fail closed so an unresolvable target cannot produce a partial edit.
			}

			List<TextEdit> textEdits = GetOrCreateTextEditBucket(editsByFile, filePath);
			AppendTextEdits(edits, textEdits);
		}

		return true;
	}

	private static bool ParseDocumentChanges(
		IReadOnlyList<WorkspaceDocumentChangePayload>? documentChanges,
		Dictionary<string, List<TextEdit>> editsByFile,
		Dictionary<string, int> statedVersions,
		ILogger? logger,
		FileUriAuthorityPolicy authority,
		int? maxLoggedTextCharacters
	)
	{
		if (documentChanges is null)
			return true;

		for (int i = 0; i < documentChanges.Count; i++)
		{
			WorkspaceDocumentChangePayload documentChange = documentChanges[i];

			if (documentChange.IsResourceOperation)
			{
				logger?.LogWarning(
					"Ignoring workspace edit because it contains unsupported resource operation '{Kind}' (uri: '{Uri}', oldUri: '{OldUri}', newUri: '{NewUri}').",
					LoggedServerText.Cut(documentChange.Kind, maxLoggedTextCharacters),
					LoggedServerText.Cut(documentChange.Uri, maxLoggedTextCharacters) ?? string.Empty,
					LoggedServerText.Cut(documentChange.OldUri, maxLoggedTextCharacters) ?? string.Empty,
					LoggedServerText.Cut(documentChange.NewUri, maxLoggedTextCharacters) ?? string.Empty
				);

				return false; // Resource operations cannot be represented by the shared edit model (see WorkspaceEdit), so fail closed.
			}

			if (!FileUriConversion.TryGetPath(documentChange.TextDocument?.Uri, authority, out string filePath))
			{
				logger?.LogWarning(
					"Ignoring workspace edit because a document-change URI could not be resolved to a local file path (uri: '{Uri}').",
					LoggedServerText.Cut(documentChange.TextDocument?.Uri, maxLoggedTextCharacters) ?? string.Empty
				);

				return false; // Fail closed so an unresolvable target cannot produce a partial edit.
			}

			List<TextEdit> textEdits = GetOrCreateTextEditBucket(editsByFile, filePath);
			AppendTextEdits(documentChange.Edits, textEdits);

			if (documentChange.TextDocument?.Version is { } statedVersion)
			{
				statedVersions[filePath] = statedVersions.TryGetValue(filePath, out int earlierVersion)
					? Math.Min(earlierVersion, statedVersion)
					: statedVersion;
			}
		}

		return true;
	}

	// The server states a version in the numbering of the texts the provider sent it, and the host states its own for each of them.
	private static long? GetHostVersion(Func<string, int, long?>? hostVersionOf, string filePath, Dictionary<string, int> statedVersions) =>
		hostVersionOf is not null && statedVersions.TryGetValue(filePath, out int statedVersion) ? hostVersionOf(filePath, statedVersion) : null;

	/// <summary>Tries to convert a single protocol edit into a shared text edit.</summary>
	/// <param name="edit">The protocol edit to convert.</param>
	/// <param name="textEdit">The converted edit when successful.</param>
	/// <returns><see langword="true"/> when the edit has a valid range and replacement text; otherwise, <see langword="false"/>.</returns>
	private static bool TryParseTextEdit(TextEditPayload edit, [NotNullWhen(true)] out TextEdit? textEdit)
	{
		textEdit = null;

		if (!ProtocolRangeConversion.TryGetTextPositionRange(edit.Range, out TextPositionRange range) || edit.NewText is null)
			return false;

		textEdit = new TextEdit(range, edit.NewText);
		return true;
	}

	/// <summary>Returns the edit bucket for <paramref name="filePath"/>, creating it when absent.</summary>
	/// <param name="editsByFile">The per-file edit buckets.</param>
	/// <param name="filePath">The normalized target file path.</param>
	/// <returns>The bucket that receives the converted edits for the file.</returns>
	private static List<TextEdit> GetOrCreateTextEditBucket(Dictionary<string, List<TextEdit>> editsByFile, string filePath)
	{
		if (!editsByFile.TryGetValue(filePath, out List<TextEdit>? textEdits))
		{
			textEdits = [];
			editsByFile[filePath] = textEdits;
		}

		return textEdits;
	}
}
