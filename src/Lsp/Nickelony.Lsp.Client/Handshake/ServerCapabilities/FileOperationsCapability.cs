using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the file operations that the server wants to hear about, each under its filters.</summary>
internal sealed record FileOperationsCapability
{
	/// <summary>The files whose creation the server wants a <c>workspace/didCreateFiles</c> notification for.</summary>
	[JsonPropertyName("didCreate")]
	public FileOperationRegistrationOptionsPayload? DidCreate { get; init; }

	/// <summary>The files whose creation the server answers a <c>workspace/willCreateFiles</c> request for.</summary>
	[JsonPropertyName("willCreate")]
	public FileOperationRegistrationOptionsPayload? WillCreate { get; init; }

	/// <summary>The files whose rename the server wants a <c>workspace/didRenameFiles</c> notification for.</summary>
	[JsonPropertyName("didRename")]
	public FileOperationRegistrationOptionsPayload? DidRename { get; init; }

	/// <summary>The files whose rename the server answers a <c>workspace/willRenameFiles</c> request for.</summary>
	[JsonPropertyName("willRename")]
	public FileOperationRegistrationOptionsPayload? WillRename { get; init; }

	/// <summary>The files whose deletion the server wants a <c>workspace/didDeleteFiles</c> notification for.</summary>
	[JsonPropertyName("didDelete")]
	public FileOperationRegistrationOptionsPayload? DidDelete { get; init; }

	/// <summary>The files whose deletion the server answers a <c>workspace/willDeleteFiles</c> request for.</summary>
	[JsonPropertyName("willDelete")]
	public FileOperationRegistrationOptionsPayload? WillDelete { get; init; }
}
