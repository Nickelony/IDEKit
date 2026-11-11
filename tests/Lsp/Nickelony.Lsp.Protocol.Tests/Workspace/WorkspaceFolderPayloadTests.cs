using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers the payloads of the workspace folders: what the server states and what the client sends when a folder joins or leaves.</summary>
[TestClass]
public sealed class WorkspaceFolderPayloadTests
{
	[TestMethod]
	public void WorkspaceFoldersCapability_ReadsTheBooleanAndTheStringFormOfChangeNotifications()
	{
		WorkspaceCapability asBoolean = ReadWorkspace("""{ "workspaceFolders": { "supported": true, "changeNotifications": true } }""");
		WorkspaceCapability asIdentifier = ReadWorkspace("""{ "workspaceFolders": { "supported": true, "changeNotifications": "folders-1" } }""");

		Assert.AreEqual(new WorkspaceFoldersCapability(Supported: true, ChangeNotifications: true), asBoolean.WorkspaceFolders);
		Assert.AreEqual(new WorkspaceFoldersCapability(Supported: true, ChangeNotifications: true), asIdentifier.WorkspaceFolders);
	}

	[TestMethod]
	public void WorkspaceFoldersCapability_WithoutChangeNotifications_AsksForNone()
	{
		Assert.AreEqual(
			new WorkspaceFoldersCapability(Supported: true, ChangeNotifications: false),
			ReadWorkspace("""{ "workspaceFolders": { "supported": true } }""").WorkspaceFolders
		);

		Assert.AreEqual(
			new WorkspaceFoldersCapability(Supported: false, ChangeNotifications: false),
			ReadWorkspace("""{ "workspaceFolders": { "changeNotifications": "" } }""").WorkspaceFolders
		);

		Assert.AreEqual(
			new WorkspaceFoldersCapability(Supported: false, ChangeNotifications: false),
			ReadWorkspace("""{ "workspaceFolders": { "changeNotifications": 3 } }""").WorkspaceFolders
		);
	}

	[TestMethod]
	public void WorkspaceFoldersCapability_ThatIsNoObject_CountsAsNoSupport() =>
		Assert.AreEqual(default(WorkspaceFoldersCapability), ReadWorkspace("""{ "workspaceFolders": true }""").WorkspaceFolders);

	[TestMethod]
	public void ServerCapabilities_WithoutAWorkspaceGroup_StatesNoFolderSupport()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "textDocumentSync": 1 }""");
		Assert.IsNull(capabilities.Workspace);
	}

	[TestMethod]
	public void WorkspaceFoldersCapability_WritesTheObjectForm()
	{
		string json = JsonSerializer.Serialize(new WorkspaceFoldersCapability(Supported: true, ChangeNotifications: false));
		Assert.AreEqual("""{"supported":true,"changeNotifications":false}""", json);
	}

	[TestMethod]
	public void DidChangeWorkspaceFoldersParams_WritesTheAddedAndRemovedFoldersUnderEvent()
	{
		var payload = new DidChangeWorkspaceFoldersParams(
			new WorkspaceFoldersChangeEventPayload([new WorkspaceFolder("file:///added", "added")], [new WorkspaceFolder("file:///removed", "removed")])
		);

		string json = JsonSerializer.Serialize(payload, LspSerialization.ForPayloads());

		Assert.AreEqual(
			"""{"event":{"added":[{"uri":"file:///added","name":"added"}],"removed":[{"uri":"file:///removed","name":"removed"}]}}""",
			json
		);
	}

	private static WorkspaceCapability ReadWorkspace(string workspaceJson)
	{
		return WireJsonTestHelpers.Deserialize<ServerCapabilities>($$"""{ "workspace": {{workspaceJson}} }""").Workspace
		?? throw new InvalidOperationException("The capabilities should carry a workspace group.");
	}
}
