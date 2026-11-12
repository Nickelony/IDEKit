using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers the payloads of the file operations: what the server states and what the client sends.</summary>
[TestClass]
public sealed class FileOperationPayloadTests
{
	[TestMethod]
	public void FileOperationsCapability_ReadsTheFiltersOfEachOperation()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""
			{ "workspace": { "fileOperations": {
			  "didRename": { "filters": [ { "scheme": "file", "pattern": { "glob": "**/*.lua", "matches": "file", "options": { "ignoreCase": true } } } ] },
			  "willRename": { "filters": [ { "pattern": { "glob": "**/*" } } ] },
			  "willDelete": { "filters": [] }
			} } }
			"""
		);

		FileOperationsCapability operations = capabilities.Workspace!.FileOperations!;

		Assert.AreEqual(
			new FileOperationFilterPayload("file", new FileOperationPatternPayload("**/*.lua", "file", new FileOperationPatternOptionsPayload(IgnoreCase: true))),
			operations.DidRename!.Value.Filters![0]
		);

		Assert.AreEqual(new FileOperationFilterPayload(null, new FileOperationPatternPayload("**/*", null, null)), operations.WillRename!.Value.Filters![0]);
		FileOperationRegistrationPayload noFilters = operations.WillDelete!.Value;

		Assert.IsEmpty(noFilters.Filters!);
		Assert.IsNull(operations.DidCreate);
	}

	[TestMethod]
	public void FileOperationsCapability_AMalformedFilter_IsLeftOutAndTheRestOfTheCapabilitiesStay()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""
			{ "textDocumentSync": 2, "workspace": { "fileOperations": { "didRename": { "filters": [
			  { "pattern": { "glob": "**/*.lua", "matches": 1 } },
			  null,
			  { "pattern": { "glob": "**/*.md" } }
			] } } } }
			"""
		);

		FileOperationFilterPayload filter = Assert.ContainsSingle(capabilities.Workspace!.FileOperations!.DidRename!.Value.Filters!);

		Assert.AreEqual("**/*.md", filter.Pattern.Glob);
		Assert.IsNotNull(capabilities.TextDocumentSync);
	}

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
