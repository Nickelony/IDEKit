using System.Text.Json;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Covers the file operations that the server states in its capabilities.</summary>
[TestClass]
public sealed class FileOperationsCapabilityTests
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
			new FileOperationFilterPayload(
				"file",
				new FileOperationPatternPayload("**/*.lua", FileOperationPatternKind.File, new FileOperationPatternOptionsPayload(IgnoreCase: true))
			),

			operations.DidRename!.Value.Filters![0]
		);

		Assert.AreEqual(
			new FileOperationFilterPayload(null, new FileOperationPatternPayload("**/*", null, null)),
			operations.WillRename!.Value.Filters![0]
		);

		FileOperationRegistrationOptionsPayload noFilters = operations.WillDelete!.Value;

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
}
