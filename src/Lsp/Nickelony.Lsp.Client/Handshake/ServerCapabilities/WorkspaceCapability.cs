using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the <c>workspace</c> group of the server capabilities.</summary>
internal sealed record WorkspaceCapability
{
	/// <summary>The server's support for workspace folders, or <see langword="null"/> when it states none.</summary>
	[JsonPropertyName("workspaceFolders")]
	public WorkspaceFoldersCapability? WorkspaceFolders { get; init; }

	/// <summary>
	/// The file operations the server wants to hear about, or <see langword="null"/> when it states none.
	/// </summary>
	[JsonPropertyName("fileOperations")]
	public FileOperationsCapability? FileOperations { get; init; }
}
