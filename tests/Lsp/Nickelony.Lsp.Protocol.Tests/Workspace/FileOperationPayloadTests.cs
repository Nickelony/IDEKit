using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers what the client sends for the file operations.</summary>
[TestClass]
public sealed class FileOperationPayloadTests
{
	[TestMethod]
	public void CreateFilesParams_WritesTheFilesWithTheirUris()
	{
		string json = JsonSerializer.Serialize(new CreateFilesParams([new FileCreatePayload("file:///a.lua")]), LspSerialization.ForPayloads());
		Assert.AreEqual("""{"files":[{"uri":"file:///a.lua"}]}""", json);
	}

	[TestMethod]
	public void RenameFilesParams_WritesTheOldAndTheNewUri()
	{
		string json = JsonSerializer.Serialize(
			new RenameFilesParams([new FileRenamePayload("file:///old.lua", "file:///new.lua")]),
			LspSerialization.ForPayloads()
		);

		Assert.AreEqual("""{"files":[{"oldUri":"file:///old.lua","newUri":"file:///new.lua"}]}""", json);
	}

	[TestMethod]
	public void DeleteFilesParams_WritesTheFilesWithTheirUris()
	{
		string json = JsonSerializer.Serialize(new DeleteFilesParams([new FileDeletePayload("file:///a.lua")]), LspSerialization.ForPayloads());
		Assert.AreEqual("""{"files":[{"uri":"file:///a.lua"}]}""", json);
	}
}
