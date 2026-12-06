using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Converts an LSP <c>WorkspaceEdit</c> payload into the shared <see cref="WorkspaceEdit"/> model.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The rules are protocol-level, not language-specific: LSP defines <c>changes</c> and <c>documentChanges</c>
/// as alternative representations of the same edit set, so <c>documentChanges</c> takes precedence; a list that yields
/// no usable edit falls back to a populated <c>changes</c> map instead of discarding the edit.
/// </description>
/// </item>
/// <item>
/// <description>
/// An unresolvable URI, a target in a document that is no file and that the provider does not track, or a resource
/// operation that the host did not opt in to fails the whole response closed, because a partial rename must not come
/// from a target that cannot be represented.
/// </description>
/// </item>
/// <item>
/// <description>
/// For a host that opted in, a <c>documentChanges</c> list with a resource operation becomes an ordered edit,
/// so each text entry stays a step of its own and keeps its place beside the operations. A file operation needs file
/// targets under the same authority rule, and an operation that lacks a member or names another kind of target fails
/// the response closed. The <c>changes</c> map is not read for such a list.
/// </description>
/// </item>
/// <item>
/// <description>
/// Individual text edits that cannot be mapped to a document range, or whose <c>newText</c> is missing,
/// are skipped rather than approximated: a malformed payload must not silently turn into a deletion.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <c>documentChanges</c>
/// entry that states the version of its document, as the server numbered the texts the provider synchronized,
/// becomes the host's version of that text, so <see cref="TextDocumentEdit.Version"/> is in the host's numbering.
/// An entry whose version is <see langword="null"/>, whose document the provider does not track, or whose document
/// the host never numbered states none.
/// </description>
/// </item>
/// <item>
/// <description>
/// A version that the host numbered the document for but the provider cannot map, because the text
/// had no host version or the record of it is gone, stays a stated version that matches no text, so the applier refuses
/// the edit instead of planning it unchecked. Entries of one document that state different versions keep the lowest,
/// because they cannot all address the text the document holds.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal static class WorkspaceEditParser
{
	/// <summary>Parses a workspace edit from a server response.</summary>
	/// <returns>
	/// The parsed workspace edit, or <see langword="null"/> when no valid edits are present or the response contains
	/// an unsupported resource operation, an unresolvable URI or an untracked document that is no file.
	/// </returns>
	/// <remarks>
	/// The <paramref name="hostVersionOf"/> delegate maps a document and the version
	/// the server states for it to the host's version of that text, to
	/// <see cref="TextDocumentEdit.UnknownVersion"/> when the host numbers the document but not that text, or to
	/// <see langword="null"/> when the document has no host versions; a <see langword="null"/> delegate states no
	/// version. A document URI with a remote authority becomes what <paramref name="authority"/> decides, and the edit
	/// fails closed when the URI is rejected. A document that is no file is a target only when
	/// <paramref name="isTracked"/> says the provider tracks it; a <see langword="null"/> delegate tracks none, so
	/// such an edit fails closed. A create, rename or delete in the response is kept only with
	/// <paramref name="allowsResourceOperations"/>.
	/// </remarks>
	internal static WorkspaceEdit? Parse(
		WorkspaceEditPayload? response,
		DocumentIdentityPolicy identityPolicy,
		ILogger? logger = null,
		Func<DocumentUri, int, long?>? hostVersionOf = null,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		Func<DocumentUri, bool>? isTracked = null,
		ServerPositionMapper? positions = null,
		bool allowsResourceOperations = false
	)
	{
		if (response is null)
			return null;

		ServerLineMapCache? lineMaps = positions?.Begin();
		IReadOnlyDictionary<string, ChangeAnnotation>? annotations = ReadAnnotations(response.Value.ChangeAnnotations);

		var editsByDocument = new Dictionary<DocumentUri, List<TextEdit>>(identityPolicy.Comparer);
		var statedVersions = new Dictionary<DocumentUri, int>(identityPolicy.Comparer);

		// A list with a file operation keeps the order of its steps, because a later step can address the file an earlier step created or moved.
		if (allowsResourceOperations && response.Value.DocumentChanges is { } steps && steps.Any(static step => step.IsResourceOperation))
			return ParseOrdered(steps, hostVersionOf, logger, authority, isTracked, maxLoggedTextCharacters, lineMaps, annotations);

		// documentChanges takes precedence; it fails closed for resource operations and unresolvable URIs.
		if (
			response.Value.DocumentChanges is not null
			&& !ParseDocumentChanges(
				documentChanges: response.Value.DocumentChanges,
				editsByDocument,
				statedVersions,
				logger,
				authority,
				isTracked,
				maxLoggedTextCharacters,
				lineMaps,
				annotations
			)
		)
		{
			return null;
		}

		// A documentChanges list that produced no usable edit - because it is absent, empty, or every
		// edit was skipped - is treated as absent so it cannot silently discard a populated changes map.
		if (
			!HasUsableEdit(editsByDocument)
			&& (
				!ParseChangeMap(changes: response.Value.Changes, editsByDocument, logger, authority, isTracked, maxLoggedTextCharacters, lineMaps)
				|| !HasUsableEdit(editsByDocument)
			)
		)
		{
			return null;
		}

		var documentEdits = new List<TextDocumentEdit>(editsByDocument.Count);

		foreach ((DocumentUri documentUri, List<TextEdit> textEdits) in editsByDocument)
		{
			if (textEdits.Count == 0)
				continue;

			documentEdits.Add(new TextDocumentEdit(documentUri, textEdits) { Version = GetHostVersion(hostVersionOf, documentUri, statedVersions) });
		}

		return documentEdits.Count == 0 ? null : new WorkspaceEdit(documentEdits);
	}

	/// <summary>Converts the convertible edits of a protocol text-edit list, such as a formatting response.</summary>
	/// <param name="edits">The protocol edits to convert, or <see langword="null"/> when unavailable.</param>
	/// <param name="documentUri">The document the edits are for.</param>
	/// <param name="positions">
	/// Converts the server's positions to the host's line numbering, or <see langword="null"/> for none.
	/// </param>
	/// <returns>The converted edits in response order, or an empty list when none are present.</returns>
	internal static IReadOnlyList<TextEdit> ParseTextEdits(
		IReadOnlyList<TextEditPayload>? edits,
		DocumentUri documentUri,
		ServerPositionMapper? positions = null
	)
	{
		var textEdits = new List<TextEdit>(edits?.Count ?? 0);

		AppendTextEdits(edits, textEdits, documentUri, lineMaps: positions?.Begin());
		return textEdits;
	}

	/// <summary>Appends the convertible edits from <paramref name="edits"/> to <paramref name="textEdits"/>.</summary>
	/// <param name="edits">The protocol edits to convert, or <see langword="null"/> when unavailable.</param>
	/// <param name="textEdits">The destination list that receives the converted edits.</param>
	/// <param name="documentUri">The document the edits are for.</param>
	/// <param name="lineMaps">
	/// Converts the server's positions to the host's line numbering, or <see langword="null"/> for none.
	/// </param>
	/// <param name="annotations">
	/// The change annotations of the edit by identifier, or <see langword="null"/> when it declares none.
	/// </param>
	private static void AppendTextEdits(
		IReadOnlyList<TextEditPayload>? edits,
		List<TextEdit> textEdits,
		DocumentUri documentUri,
		ServerLineMapCache? lineMaps,
		IReadOnlyDictionary<string, ChangeAnnotation>? annotations = null
	)
	{
		if (edits is null)
			return;

		for (int i = 0; i < edits.Count; i++)
		{
			if (TryParseTextEdit(edit: edits[i], documentUri, lineMaps, annotations, out TextEdit? textEdit))
				textEdits.Add(textEdit);
		}
	}

	private static bool HasUsableEdit(Dictionary<DocumentUri, List<TextEdit>> editsByDocument)
	{
		foreach (List<TextEdit> textEdits in editsByDocument.Values)
		{
			if (textEdits.Count > 0)
				return true;
		}

		return false;
	}

	private static bool ParseChangeMap(
		IReadOnlyDictionary<string, IReadOnlyList<TextEditPayload>?>? changes,
		Dictionary<DocumentUri, List<TextEdit>> editsByDocument,
		ILogger? logger,
		FileUriAuthorityPolicy authority,
		Func<DocumentUri, bool>? isTracked,
		int? maxLoggedTextCharacters,
		ServerLineMapCache? lineMaps
	)
	{
		// A null map is an absent representation, not a failure.
		if (changes is null)
			return true;

		foreach ((string uri, IReadOnlyList<TextEditPayload>? edits) in changes)
		{
			if (!TryReadTarget(uriText: uri, authority, isTracked, out DocumentUri? documentUri))
			{
				logger?.LogWarning(
					"Ignoring workspace edit because a change-map URI could not be resolved to a file or a tracked document (uri: '{Uri}').",
					TextTruncator.Truncate(uri, maxLoggedTextCharacters)
				);

				return false; // Fail closed so an unresolvable target cannot produce a partial edit.
			}

			List<TextEdit> textEdits = GetOrCreateTextEditBucket(editsByDocument, documentUri);
			AppendTextEdits(edits, textEdits, documentUri, lineMaps);
		}

		return true;
	}

	// Keeps every step in the order the server sent it. A text entry becomes a document edit of its own, so entries of one document stay apart
	// when a file operation lies between them, and an entry with no convertible edit is dropped.
	private static WorkspaceEdit? ParseOrdered(
		IReadOnlyList<WorkspaceDocumentChangePayload> steps,
		Func<DocumentUri, int, long?>? hostVersionOf,
		ILogger? logger,
		FileUriAuthorityPolicy authority,
		Func<DocumentUri, bool>? isTracked,
		int? maxLoggedTextCharacters,
		ServerLineMapCache? lineMaps,
		IReadOnlyDictionary<string, ChangeAnnotation>? annotations
	)
	{
		List<WorkspaceChange> changes = new(steps.Count);

		foreach (WorkspaceDocumentChangePayload step in steps)
		{
			if (step.IsResourceOperation)
			{
				if (ToOperation(step, authority, annotations) is not { } operation)
				{
					logger?.LogWarning(
						"Ignoring workspace edit because a file operation lacks a member or names a target that is not a local file (kind: '{Kind}', uri: '{Uri}', oldUri: '{OldUri}', newUri: '{NewUri}').",
						TextTruncator.Truncate(step.Kind, maxLoggedTextCharacters),
						TextTruncator.Truncate(step.Uri, maxLoggedTextCharacters) ?? string.Empty,
						TextTruncator.Truncate(step.OldUri, maxLoggedTextCharacters) ?? string.Empty,
						TextTruncator.Truncate(step.NewUri, maxLoggedTextCharacters) ?? string.Empty
					);

					return null; // Fail closed so a file operation that cannot be carried out cannot produce a partial edit.
				}

				changes.Add(operation);
				continue;
			}

			if (!TryReadTarget(uriText: step.TextDocument?.Uri, authority, isTracked, out DocumentUri? documentUri))
			{
				logger?.LogWarning(
					"Ignoring workspace edit because a document-change URI could not be resolved to a file or a tracked document (uri: '{Uri}').",
					TextTruncator.Truncate(step.TextDocument?.Uri, maxLoggedTextCharacters) ?? string.Empty
				);

				return null; // Fail closed so an unresolvable target cannot produce a partial edit.
			}

			List<TextEdit> textEdits = [];
			AppendTextEdits(edits: step.Edits, textEdits, documentUri, lineMaps, annotations);

			if (textEdits.Count == 0)
				continue;

			long? version =
				step.TextDocument?.Version is { } statedVersion && hostVersionOf is not null ? hostVersionOf(documentUri, statedVersion) : null;

			changes.Add(new TextDocumentEdit(documentUri, textEdits) { Version = version });
		}

		return changes.Count == 0 ? null : new WorkspaceEdit(changes);
	}

	// An option the server left out is false. An entry that lacks a member of its operation, or names a target that is no local file, has no operation.
	private static ResourceOperation? ToOperation(
		WorkspaceDocumentChangePayload change,
		FileUriAuthorityPolicy authority,
		IReadOnlyDictionary<string, ChangeAnnotation>? annotations
	)
	{
		WorkspaceResourceOperationOptionsPayload? options = change.Options;
		ChangeAnnotation? annotation = FindAnnotation(annotations, change.AnnotationId);

		return change.Kind switch
		{
			WorkspaceDocumentChangePayload.CreateKind when TryReadFile(change.Uri, authority, out DocumentUri? target) => new CreateFile(target)
			{
				Overwrite = options?.Overwrite == true,
				IgnoreIfExists = options?.IgnoreIfExists == true,
				Annotation = annotation,
			},

			WorkspaceDocumentChangePayload.RenameKind
				when TryReadFile(change.OldUri, authority, out DocumentUri? source)
					&& TryReadFile(change.NewUri, authority, out DocumentUri? destination) => new RenameFile(source, destination)
			{
				Overwrite = options?.Overwrite == true,
				IgnoreIfExists = options?.IgnoreIfExists == true,
				Annotation = annotation,
			},

			WorkspaceDocumentChangePayload.DeleteKind when TryReadFile(change.Uri, authority, out DocumentUri? doomed) => new DeleteFile(doomed)
			{
				Recursive = options?.Recursive == true,
				IgnoreIfNotExists = options?.IgnoreIfNotExists == true,
				Annotation = annotation,
			},

			_ => null,
		};
	}

	// A file operation changes the file system, so its target must be a file; a tracked document that is no file has none to change.
	private static bool TryReadFile(string? uriText, FileUriAuthorityPolicy authority, [NotNullWhen(true)] out DocumentUri? documentUri) =>
		DocumentUri.TryParse(uriText, authority, out documentUri) && documentUri.IsFile;

	private static bool ParseDocumentChanges(
		IReadOnlyList<WorkspaceDocumentChangePayload>? documentChanges,
		Dictionary<DocumentUri, List<TextEdit>> editsByDocument,
		Dictionary<DocumentUri, int> statedVersions,
		ILogger? logger,
		FileUriAuthorityPolicy authority,
		Func<DocumentUri, bool>? isTracked,
		int? maxLoggedTextCharacters,
		ServerLineMapCache? lineMaps,
		IReadOnlyDictionary<string, ChangeAnnotation>? annotations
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
					TextTruncator.Truncate(documentChange.Kind, maxLoggedTextCharacters),
					TextTruncator.Truncate(documentChange.Uri, maxLoggedTextCharacters) ?? string.Empty,
					TextTruncator.Truncate(documentChange.OldUri, maxLoggedTextCharacters) ?? string.Empty,
					TextTruncator.Truncate(documentChange.NewUri, maxLoggedTextCharacters) ?? string.Empty
				);

				return false; // Resource operations cannot be represented by the shared edit model (see WorkspaceEdit), so fail closed.
			}

			if (!TryReadTarget(uriText: documentChange.TextDocument?.Uri, authority, isTracked, out DocumentUri? documentUri))
			{
				logger?.LogWarning(
					"Ignoring workspace edit because a document-change URI could not be resolved to a file or a tracked document (uri: '{Uri}').",
					TextTruncator.Truncate(documentChange.TextDocument?.Uri, maxLoggedTextCharacters) ?? string.Empty
				);

				return false; // Fail closed so an unresolvable target cannot produce a partial edit.
			}

			List<TextEdit> textEdits = GetOrCreateTextEditBucket(editsByDocument, documentUri);
			AppendTextEdits(edits: documentChange.Edits, textEdits, documentUri, lineMaps, annotations);

			if (documentChange.TextDocument?.Version is { } statedVersion)
			{
				statedVersions[documentUri] = statedVersions.TryGetValue(documentUri, out int earlierVersion)
					? Math.Min(earlierVersion, statedVersion)
					: statedVersion;
			}
		}

		return true;
	}

	// A file target keeps the authority rule. A target that is no file is an edit only for a document the provider tracks, because a host can
	// open a file by its path and has no way to open any other document.
	private static bool TryReadTarget(
		string? uriText,
		FileUriAuthorityPolicy authority,
		Func<DocumentUri, bool>? isTracked,
		[NotNullWhen(true)] out DocumentUri? documentUri
	)
	{
		return DocumentUri.TryParse(uriText, authority, out documentUri) && (documentUri.IsFile || isTracked?.Invoke(documentUri) == true);
	}

	// The server states a version in the numbering of the texts the provider sent it, and the host states its own for each of them.
	private static long? GetHostVersion(
		Func<DocumentUri, int, long?>? hostVersionOf,
		DocumentUri documentUri,
		Dictionary<DocumentUri, int> statedVersions
	)
	{
		return hostVersionOf is not null && statedVersions.TryGetValue(documentUri, out int statedVersion)
			? hostVersionOf(documentUri, statedVersion)
			: null;
	}

	/// <summary>Tries to convert a single protocol edit into a shared text edit.</summary>
	/// <param name="edit">The protocol edit to convert.</param>
	/// <param name="documentUri">The document the edit is for.</param>
	/// <param name="lineMaps">
	/// Converts the server's positions to the host's line numbering, or <see langword="null"/> for none.
	/// </param>
	/// <param name="annotations">
	/// The change annotations of the edit by identifier, or <see langword="null"/> when it declares none.
	/// </param>
	/// <param name="textEdit">The converted edit when successful.</param>
	/// <returns>
	/// <see langword="true"/> when the edit has a valid range and replacement text; otherwise, <see langword="false"/>.
	/// </returns>
	private static bool TryParseTextEdit(
		TextEditPayload edit,
		DocumentUri documentUri,
		ServerLineMapCache? lineMaps,
		IReadOnlyDictionary<string, ChangeAnnotation>? annotations,
		[NotNullWhen(true)] out TextEdit? textEdit
	)
	{
		textEdit = null;

		if (!ProtocolRangeConversion.TryGetTextPositionRange(edit.Range, out TextPositionRange range) || edit.NewText is null)
			return false;

		textEdit = new TextEdit(lineMaps?.ToHost(documentUri, range) ?? range, edit.NewText)
		{
			Annotation = FindAnnotation(annotations, edit.AnnotationId),
		};

		return true;
	}

	/// <summary>Reads the change annotations a workspace edit declares, by identifier.</summary>
	/// <param name="declared">
	/// The annotations of the payload, or <see langword="null"/> when the server sent none.
	/// </param>
	/// <returns>
	/// The annotations by identifier, or <see langword="null"/> when there are none. An annotation without a label
	/// takes its identifier as the label.
	/// </returns>
	private static Dictionary<string, ChangeAnnotation>? ReadAnnotations(IReadOnlyDictionary<string, WorkspaceEditChangeAnnotationPayload>? declared)
	{
		if (declared is not { Count: > 0 })
			return null;

		var annotations = new Dictionary<string, ChangeAnnotation>(declared.Count, StringComparer.Ordinal);

		foreach ((string id, WorkspaceEditChangeAnnotationPayload payload) in declared)
		{
			annotations[id] = new ChangeAnnotation(string.IsNullOrWhiteSpace(payload.Label) ? id : payload.Label)
			{
				Description = payload.Description,
				NeedsConfirmation = payload.NeedsConfirmation == true,
			};
		}

		return annotations;
	}

	// An identifier that the edit does not declare names no annotation, so the change applies as an unannotated one.
	private static ChangeAnnotation? FindAnnotation(IReadOnlyDictionary<string, ChangeAnnotation>? annotations, string? annotationId)
	{
		return annotations is not null && annotationId is not null && annotations.TryGetValue(annotationId, out ChangeAnnotation? annotation)
			? annotation
			: null;
	}

	/// <summary>Returns the edit bucket for <paramref name="documentUri"/>, creating it when absent.</summary>
	/// <param name="editsByDocument">The per-document edit buckets.</param>
	/// <param name="documentUri">The target document.</param>
	/// <returns>The bucket that receives the converted edits for the file.</returns>
	private static List<TextEdit> GetOrCreateTextEditBucket(Dictionary<DocumentUri, List<TextEdit>> editsByDocument, DocumentUri documentUri)
	{
		if (!editsByDocument.TryGetValue(documentUri, out List<TextEdit>? textEdits))
		{
			textEdits = [];
			editsByDocument[documentUri] = textEdits;
		}

		return textEdits;
	}
}
