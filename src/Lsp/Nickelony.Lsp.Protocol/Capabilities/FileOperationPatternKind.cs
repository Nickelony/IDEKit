namespace Nickelony.Lsp.Protocol;

/// <summary>Describes what the pattern of a file operation filter selects, using the LSP <c>FileOperationPatternKind</c> mapping.</summary>
/// <remarks>
/// The protocol spells the values <c>file</c> and <c>folder</c>, and they serialize that way through
/// <see cref="FileOperationPatternPayload.Matches"/>. A string that the protocol does not define reads as no kind,
/// which selects files and folders alike.
/// The enum can grow as a later protocol version adds a kind, so a host that switches over it keeps a default branch.
/// </remarks>
public enum FileOperationPatternKind
{
	/// <summary>The pattern selects files; the wire value is <c>file</c>.</summary>
	File = 0,

	/// <summary>The pattern selects folders; the wire value is <c>folder</c>.</summary>
	Folder = 1,
}
