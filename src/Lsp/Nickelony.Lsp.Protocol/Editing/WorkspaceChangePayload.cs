namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one entry of the <c>documentChanges</c> of a workspace edit, as one of the four shapes the protocol allows.</summary>
/// <remarks>
/// <para>
/// The entry is either a text-document edit or one of the three resource operations. <see cref="WorkspaceDocumentChangePayload"/> is the flat
/// form that the wire reader fills, and <see cref="WorkspaceDocumentChangePayload.ToTypedChange"/> converts it, so a host matches on the case
/// instead of testing <see cref="WorkspaceDocumentChangePayload.Kind"/> and the nullable members.
/// </para>
/// <para>
/// The types are a read model and are not serialized themselves.
/// </para>
/// </remarks>
public abstract record WorkspaceChangePayload;

/// <summary>Represents the edits of one text document.</summary>
/// <param name="TextDocument">The target document, with the version the edits were computed against when the server sent one.</param>
/// <param name="Edits">The edits to apply to the document.</param>
public sealed record TextDocumentEditPayload(OptionalVersionedTextDocumentIdentifier TextDocument, IReadOnlyList<TextEditPayload> Edits)
	: WorkspaceChangePayload;

/// <summary>Represents the creation of a file or folder.</summary>
/// <param name="Uri">The URI of the resource to create.</param>
/// <param name="Options">The options of the operation, or <see langword="null"/> when the server sent none.</param>
public sealed record CreateFilePayload(string Uri, WorkspaceResourceOperationOptionsPayload? Options) : WorkspaceChangePayload;

/// <summary>Represents the rename or move of a file or folder.</summary>
/// <param name="OldUri">The URI of the resource before the rename.</param>
/// <param name="NewUri">The URI of the resource after the rename.</param>
/// <param name="Options">The options of the operation, or <see langword="null"/> when the server sent none.</param>
public sealed record RenameFilePayload(string OldUri, string NewUri, WorkspaceResourceOperationOptionsPayload? Options) : WorkspaceChangePayload;

/// <summary>Represents the deletion of a file or folder.</summary>
/// <param name="Uri">The URI of the resource to delete.</param>
/// <param name="Options">The options of the operation, or <see langword="null"/> when the server sent none.</param>
public sealed record DeleteFilePayload(string Uri, WorkspaceResourceOperationOptionsPayload? Options) : WorkspaceChangePayload;
