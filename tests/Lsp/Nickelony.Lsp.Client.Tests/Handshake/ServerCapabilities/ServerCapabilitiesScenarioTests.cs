using System.Text.Json;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Covers how the handshake reads the server capabilities of each feature from the wire.</summary>
[TestClass]
public sealed class ServerCapabilitiesScenarioTests
{
	[TestMethod]
	[DataRow("true", true, null)]
	[DataRow("{}", true, null)]
	[DataRow("""{ "resolveProvider": true }""", true, true)]
	[DataRow("""{ "resolveProvider": false }""", true, false)]
	[DataRow("null", false, null)]
	public void CapabilityRead_ReportsSupportAndTheResolveFlag(string json, bool expectedSupport, bool? expectedResolveProvider)
	{
		CodeLensProviderCapability capability = WireJsonTestHelpers.Deserialize<CodeLensProviderCapability>(json);

		Assert.AreEqual(expectedSupport, capability.IsSupported);
		Assert.AreEqual(expectedResolveProvider, capability.ResolveProvider);

		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			$$"""{ "codeLensProvider": {{json}}, "hoverProvider": true }"""
		);

		Assert.AreEqual(capability, capabilities.CodeLensProvider ?? default);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}

	[TestMethod]
	public void DiagnosticProviderCapability_ReadsWorkspaceDiagnosticsOnlyWhenTheOptionIsTrue()
	{
		ServerCapabilities on = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "diagnosticProvider": { "workspaceDiagnostics": true } }""");

		ServerCapabilities off = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "diagnosticProvider": { "workspaceDiagnostics": false } }"""
		);

		ServerCapabilities odd = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "diagnosticProvider": { "workspaceDiagnostics": "yes" } }"""
		);

		Assert.IsTrue(on.DiagnosticProvider!.Value.WorkspaceDiagnostics);
		Assert.IsFalse(off.DiagnosticProvider!.Value.WorkspaceDiagnostics);
		Assert.IsFalse(odd.DiagnosticProvider!.Value.WorkspaceDiagnostics);
	}

	[TestMethod]
	[DataRow("true", true, DisplayName = "A boolean true")]
	[DataRow("false", false, DisplayName = "A boolean false")]
	[DataRow("{}", true, DisplayName = "An empty options object")]
	[DataRow("""{ "workDoneProgress": true }""", true, DisplayName = "An options object")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void ServerCapabilities_ReadTheColorProviderAsABooleanOrAnObject(string json, bool expected)
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			$$"""{ "colorProvider": {{json}}, "hoverProvider": true }"""
		);

		Assert.AreEqual(expected, capabilities.ColorProvider?.IsSupported ?? false);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}

	[TestMethod]
	public void ServerCapabilities_ReadsTheProviderAsABooleanOrAnOptionsObject()
	{
		Assert.IsTrue(
			WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "inlineCompletionProvider": true }""")!.InlineCompletionProvider?.IsSupported
		);

		Assert.IsTrue(
			WireJsonTestHelpers
				.Deserialize<ServerCapabilities>("""{ "inlineCompletionProvider": { "workDoneProgress": false } }""")!
				.InlineCompletionProvider?.IsSupported
		);

		Assert.IsNull(WireJsonTestHelpers.Deserialize<ServerCapabilities>("{}")!.InlineCompletionProvider);
	}

	[TestMethod]
	[DataRow("true", true, DisplayName = "A boolean true")]
	[DataRow("false", false, DisplayName = "A boolean false")]
	[DataRow("{}", true, DisplayName = "An empty options object")]
	[DataRow("""{ "documentSelector": null }""", true, DisplayName = "Registration options")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void ServerCapabilities_ReadTheInlineValueProviderAsABooleanOrAnObject(string json, bool expected)
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			$$"""{ "inlineValueProvider": {{json}}, "hoverProvider": true }"""
		);

		Assert.AreEqual(expected, capabilities.InlineValueProvider?.IsSupported ?? false);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}

	[TestMethod]
	[DataRow("true", true, DisplayName = "A boolean true")]
	[DataRow("false", false, DisplayName = "A boolean false")]
	[DataRow("{}", true, DisplayName = "An empty options object")]
	[DataRow("""{ "documentSelector": null }""", true, DisplayName = "Registration options")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void ServerCapabilities_ReadTheLinkedEditingRangeProviderAsABooleanOrAnObject(string json, bool expected)
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			$$"""{ "linkedEditingRangeProvider": {{json}}, "hoverProvider": true }"""
		);

		Assert.AreEqual(expected, capabilities.LinkedEditingRangeProvider?.IsSupported ?? false);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}

	[TestMethod]
	public void SemanticTokensProviderCapability_ReadsTheDeltaFlagAndTheRangeRequest()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "semanticTokensProvider": { "legend": { "tokenTypes": [], "tokenModifiers": [] }, "full": { "delta": true }, "range": true } }"""
		);

		SemanticTokensProviderCapability provider = capabilities.SemanticTokensProvider!.Value;

		Assert.IsTrue(provider.Full!.Value.IsSupported);
		Assert.IsTrue(provider.Full.Value.Delta);
		Assert.IsTrue(provider.Range!.Value.IsSupported);
	}

	[TestMethod]
	public void SemanticTokensFullPayload_AsABoolean_HasNoDelta()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "semanticTokensProvider": { "full": true } }""");

		Assert.IsFalse(capabilities.SemanticTokensProvider!.Value.Full!.Value.Delta);
		Assert.IsNull(capabilities.SemanticTokensProvider.Value.Range);
	}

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

	private static WorkspaceCapability ReadWorkspace(string workspaceJson)
	{
		return WireJsonTestHelpers.Deserialize<ServerCapabilities>($$"""{ "workspace": {{workspaceJson}} }""").Workspace
			?? throw new InvalidOperationException("The capabilities should carry a workspace group.");
	}

	[TestMethod]
	public void DiagnosticProviderCapability_ReadsTheBooleanAndTheOptionsForm()
	{
		ServerCapabilities plain = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "diagnosticProvider": true }""");

		ServerCapabilities named = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "diagnosticProvider": { "identifier": "project", "interFileDependencies": true, "workspaceDiagnostics": true } }"""
		);

		ServerCapabilities off = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "diagnosticProvider": false }""");

		Assert.AreEqual(new DiagnosticProviderCapability(IsSupported: true, Identifier: null), plain.DiagnosticProvider);
		Assert.AreEqual(new DiagnosticProviderCapability(IsSupported: true, "project", WorkspaceDiagnostics: true), named.DiagnosticProvider);
		Assert.IsFalse(plain.DiagnosticProvider!.Value.WorkspaceDiagnostics);
		Assert.IsFalse(off.DiagnosticProvider!.Value.IsSupported);
	}
}
