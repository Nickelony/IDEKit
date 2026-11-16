using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers what the client sends when a workspace folder joins or leaves.</summary>
[TestClass]
public sealed class WorkspaceFolderPayloadTests
{
	[TestMethod]
	public void DidChangeWorkspaceFoldersParams_WritesTheAddedAndRemovedFoldersUnderEvent()
	{
		var payload = new DidChangeWorkspaceFoldersParams(
			new WorkspaceFoldersChangeEventPayload(
				[new WorkspaceFolder("file:///added", "added")],
				[new WorkspaceFolder("file:///removed", "removed")]
			)
		);

		string json = JsonSerializer.Serialize(payload, LspSerialization.ForPayloads());

		Assert.AreEqual(
			"""{"event":{"added":[{"uri":"file:///added","name":"added"}],"removed":[{"uri":"file:///removed","name":"removed"}]}}""",
			json
		);
	}
}
