using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed workspace edit returned by rename and carried by code actions.</summary>
/// <remarks>
/// <para>
/// A client that supports <c>documentChanges</c> applies <see cref="DocumentChanges"/>
/// and ignores <see cref="Changes"/>, which is the specification's rule.
/// </para>
/// <para>
/// The Provider reads <see cref="Changes"/> only when <see cref="DocumentChanges"/> yields no usable edit.
/// It reads a list with a create, rename or delete (<see cref="WorkspaceDocumentChangePayload.IsResourceOperation"/>)
/// as ordered steps only when the host allows resource operations, and refuses the edit otherwise.
/// </para>
/// <para>
/// The Client hands this payload to its <c>ApplyWorkspaceEditAsync</c> hook as the server sent it, so a host
/// of that hook applies the rule itself.
/// </para>
/// </remarks>
public readonly record struct WorkspaceEditPayload
{
	/// <param name="changes">The simple URI-to-edit map returned by the server.</param>
	/// <param name="documentChanges">The structured document-change payload returned by the server.</param>
	/// <param name="changeAnnotations">The change annotations referenced by the returned edits.</param>
	[JsonConstructor]
	public WorkspaceEditPayload(
		IReadOnlyDictionary<string, IReadOnlyList<TextEditPayload>?>? changes,
		IReadOnlyList<WorkspaceDocumentChangePayload>? documentChanges,
		IReadOnlyDictionary<string, WorkspaceEditChangeAnnotationPayload>? changeAnnotations = null
	)
	{
		Changes = WorkspaceEditPayloadCloner.CloneChangeMap(changes);
		DocumentChanges = WorkspaceEditPayloadCloner.CloneDocumentChanges(documentChanges);
		ChangeAnnotations = WorkspaceEditPayloadCloner.CloneChangeAnnotations(changeAnnotations);
	}

	/// <summary>The simple URI-to-edit map returned by the server.</summary>
	/// <remarks>
	/// The returned dictionary and nested edit lists are defensive read-only snapshots. A client that supports
	/// <c>documentChanges</c> ignores this map and applies <see cref="DocumentChanges"/> instead, as the type's
	/// remarks say.
	/// </remarks>
	[JsonPropertyName("changes")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyDictionary<string, IReadOnlyList<TextEditPayload>?>? Changes { get; }

	/// <summary>The structured document-change payload returned by the server.</summary>
	/// <remarks>
	/// The returned list is a defensive read-only snapshot. A client that supports <c>documentChanges</c> applies
	/// this list and ignores <see cref="Changes"/>, as the type's remarks say.
	/// </remarks>
	[JsonPropertyName("documentChanges")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<WorkspaceDocumentChangePayload>? DocumentChanges { get; }

	/// <summary>
	/// The change annotations referenced by the returned edits, or <see langword="null"/> when the server sent none.
	/// </summary>
	/// <remarks>
	/// The returned dictionary is a defensive read-only snapshot.
	/// </remarks>
	[JsonPropertyName("changeAnnotations")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyDictionary<string, WorkspaceEditChangeAnnotationPayload>? ChangeAnnotations { get; }
}
