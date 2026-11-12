using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers the payloads of a dynamic registration: its options, the file watchers and the pull-diagnostic source.</summary>
[TestClass]
public sealed class DynamicRegistrationPayloadTests
{
	[TestMethod]
	public void CapabilityRegistrationPayload_ReadsTheRegisterOptionsAsAnElement()
	{
		CapabilityRegistrationParams parameters = WireJsonTestHelpers.Deserialize<CapabilityRegistrationParams>(
			"""{ "registrations": [ { "id": "7", "method": "textDocument/hover", "registerOptions": { "documentSelector": null } }, { "id": "8", "method": "x" } ] }"""
		);

		Assert.AreEqual("7", parameters.Registrations![0].Id);
		Assert.AreEqual(JsonValueKind.Object, parameters.Registrations[0].RegisterOptions!.Value.ValueKind);
		Assert.IsNull(parameters.Registrations[1].RegisterOptions);
	}

	[TestMethod]
	public void FileSystemWatcherPayload_ReadsEveryFormOfTheGlobPattern()
	{
		DidChangeWatchedFilesRegistrationPayload options = WireJsonTestHelpers.Deserialize<DidChangeWatchedFilesRegistrationPayload>(
			"""
			{ "watchers": [
			  { "globPattern": "**/*.cs" },
			  { "globPattern": { "baseUri": "file:///repo", "pattern": "src/**" }, "kind": 1 },
			  { "globPattern": { "baseUri": { "uri": "file:///folder", "name": "folder" }, "pattern": "*.md" }, "kind": 6 }
			] }
			"""
		);

		Assert.AreSequenceEqual(
			[
				new FileSystemWatcherPayload("**/*.cs", BaseUri: null, WatchKinds.Create | WatchKinds.Change | WatchKinds.Delete),
				new FileSystemWatcherPayload("src/**", "file:///repo", WatchKinds.Create),
				new FileSystemWatcherPayload("*.md", "file:///folder", WatchKinds.Change | WatchKinds.Delete),
			],

			[.. options.Watchers!]
		);
	}

	[TestMethod]
	public void FileSystemWatcherPayload_WithoutAGlobPattern_ReadsAnEmptyPatternAndKeepsTheNextWatcher()
	{
		DidChangeWatchedFilesRegistrationPayload options = WireJsonTestHelpers.Deserialize<DidChangeWatchedFilesRegistrationPayload>(
			"""{ "watchers": [ { "kind": 3 }, { "globPattern": "*.lua" } ] }"""
		);

		Assert.AreEqual(string.Empty, options.Watchers![0].Pattern);
		Assert.AreEqual("*.lua", options.Watchers[1].Pattern);
	}

	[TestMethod]
	[DataRow("\"7\"")]
	[DataRow("null")]
	[DataRow("true")]
	[DataRow("{ }")]
	public void FileSystemWatcherPayload_WithAKindThatIsNoNumber_CountsAsEveryKindAndKeepsTheNextWatcher(string kind)
	{
		DidChangeWatchedFilesRegistrationPayload options = WireJsonTestHelpers.Deserialize<DidChangeWatchedFilesRegistrationPayload>(
			"{ \"watchers\": [ { \"globPattern\": \"**/*.lua\", \"kind\": " + kind + " }, { \"globPattern\": \"**/*.md\" } ] }"
		);

		IReadOnlyList<FileSystemWatcherPayload> watchers = options.Watchers!;

		Assert.HasCount(2, watchers);
		Assert.AreEqual(WatchKinds.Create | WatchKinds.Change | WatchKinds.Delete, watchers[0].Kind);
	}

	[TestMethod]
	public void FileSystemWatcherPayload_WritesTheFormItRead()
	{
		string plain = JsonSerializer.Serialize(new FileSystemWatcherPayload("**/*.cs", BaseUri: null, WatchKinds.Change));
		string relative = JsonSerializer.Serialize(new FileSystemWatcherPayload("*.md", "file:///folder", WatchKinds.Create));

		Assert.AreEqual("""{"globPattern":"**/*.cs","kind":2}""", plain);
		Assert.AreEqual("""{"globPattern":{"baseUri":"file:///folder","pattern":"*.md"},"kind":1}""", relative);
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

	[TestMethod]
	public void DocumentDiagnosticParams_WritesTheIdentifierOnlyWhenItIsSet()
	{
		var document = new TextDocumentIdentifier("file:///a.lua");

		string withIdentifier = JsonSerializer.Serialize(new DocumentDiagnosticParams(document, "r1") { Identifier = "project" }, LspSerialization.ForPayloads());
		string without = JsonSerializer.Serialize(new DocumentDiagnosticParams(document), LspSerialization.ForPayloads());

		Assert.Contains("\"identifier\":\"project\"", withIdentifier);
		Assert.Contains("\"previousResultId\":\"r1\"", withIdentifier);
		Assert.DoesNotContain("identifier", without);
	}
}
