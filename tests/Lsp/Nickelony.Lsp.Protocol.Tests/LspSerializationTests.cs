using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class LspSerializationTests
{
	private const string Range = """{ "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }""";

	[TestMethod]
	[DataRow(typeof(JsonElement), """{ "member": 1 }""", "\"member\":1", DisplayName = nameof(JsonElement))]
	[DataRow(typeof(CompletionResponse), """[ { "label": "print" } ]""", "print", DisplayName = nameof(CompletionResponse))]
	[DataRow(
		typeof(DefinitionResponse),
		"""[ { "uri": "file:///workspace/a.lua", "range": """ + Range + " } ]",
		"a.lua",
		DisplayName = nameof(DefinitionResponse)
	)]
	[DataRow(typeof(HoverResponse), """{ "contents": "hover text" }""", "hover text", DisplayName = nameof(HoverResponse))]
	[DataRow(
		typeof(PublishDiagnosticsParams),
		"""{ "uri": "file:///workspace/a.lua", "diagnostics": [ { "range": """ + Range + """, "message": "diagnostic text" } ] }""",
		"diagnostic text",
		DisplayName = nameof(PublishDiagnosticsParams)
	)]
	[DataRow(
		typeof(CapabilityUnregistrationParams),
		"""{ "unregisterations": [ { "id": "1", "method": "workspace/didChangeWatchedFiles" } ] }""",
		"workspace/didChangeWatchedFiles",
		DisplayName = nameof(CapabilityUnregistrationParams)
	)]
	[DataRow(
		typeof(LocationPayload[]),
		"""[ { "uri": "file:///workspace/a.lua", "range": """ + Range + " } ]",
		"a.lua",
		DisplayName = nameof(LocationPayload) + "[]"
	)]
	[DataRow(
		typeof(TextEditPayload[]),
		"""[ { "range": """ + Range + """, "newText": "replacement" } ]""",
		"replacement",
		DisplayName = nameof(TextEditPayload) + "[]"
	)]
	[DataRow(
		typeof(WorkspaceDocumentChangePayload[]),
		"""[ { "kind": "create", "uri": "file:///workspace/new.lua" } ]""",
		"new.lua",
		DisplayName = nameof(WorkspaceDocumentChangePayload) + "[]"
	)]
	[DataRow(
		typeof(DiagnosticPayload[]),
		"""[ { "range": """ + Range + """, "message": "diagnostic text" } ]""",
		"diagnostic text",
		DisplayName = nameof(DiagnosticPayload) + "[]"
	)]
	[DataRow(
		typeof(WorkspaceConfigurationItemPayload[]),
		"""[ { "section": "lua.settings" } ]""",
		"lua.settings",
		DisplayName = nameof(WorkspaceConfigurationItemPayload) + "[]"
	)]
	[DataRow(
		typeof(CapabilityRegistrationPayload[]),
		"""[ { "id": "1", "method": "workspace/didChangeWatchedFiles" } ]""",
		"workspace/didChangeWatchedFiles",
		DisplayName = nameof(CapabilityRegistrationPayload) + "[]"
	)]
	[DataRow(
		typeof(CapabilityUnregistrationPayload[]),
		"""[ { "id": "1", "method": "workspace/didChangeWatchedFiles" } ]""",
		"workspace/didChangeWatchedFiles",
		DisplayName = nameof(CapabilityUnregistrationPayload) + "[]"
	)]
	[DataRow(
		typeof(FoldingRangePayload[]),
		"""[ { "startLine": 1, "endLine": 4, "kind": "region", "collapsedText": "..." } ]""",
		"region",
		DisplayName = nameof(FoldingRangePayload) + "[]"
	)]
	[DataRow(typeof(MessageActionItemPayload[]), """[ { "title": "Retry" } ]""", "Retry", DisplayName = nameof(MessageActionItemPayload) + "[]")]
	[DataRow(typeof(CodeActionResponse), """[ { "title": "Fix it" } ]""", "Fix it", DisplayName = nameof(CodeActionResponse))]
	[DataRow(
		typeof(DocumentSymbolResponse),
		"""[ { "name": "symbolName", "kind": 12, "range": """ + Range + """, "selectionRange": """ + Range + " } ]",
		"symbolName",
		DisplayName = nameof(DocumentSymbolResponse)
	)]
	[DataRow(
		typeof(SignatureHelpPayload),
		"""{ "signatures": [ { "label": "print(value)" } ] }""",
		"print(value)",
		DisplayName = nameof(SignatureHelpPayload)
	)]
	[DataRow(
		typeof(SignatureInformationPayload),
		"""{ "label": "print(value)" }""",
		"print(value)",
		DisplayName = nameof(SignatureInformationPayload)
	)]
	[DataRow(typeof(MarkupContentPayload), """{ "kind": "markdown", "value": "**bold**" }""", "**bold**", DisplayName = nameof(MarkupContentPayload))]
	[DataRow(typeof(InitializedParams), "{}", "{}", DisplayName = nameof(InitializedParams))]
	public void ForMessages_RoundTripsAValidPayload(Type payloadType, string json, string expectedFragment)
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		JsonSerializerOptions options = LspSerialization.ForMessages(logger);

		object? first = JsonSerializer.Deserialize(json, payloadType, options);

		string firstJson = JsonSerializer.Serialize(first, payloadType, options);
		string secondJson = JsonSerializer.Serialize(JsonSerializer.Deserialize(firstJson, payloadType, options), payloadType, options);

		Assert.IsNotNull(first);
		Assert.Contains(expectedFragment, firstJson);
		Assert.AreEqual(firstJson, secondJson);
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	[DataRow(typeof(CompletionResponse), "5", DisplayName = nameof(CompletionResponse))]
	[DataRow(typeof(DefinitionResponse), "[ 42 ]", DisplayName = nameof(DefinitionResponse))]
	[DataRow(typeof(HoverResponse), "[ 1 ]", DisplayName = nameof(HoverResponse))]
	[DataRow(typeof(PublishDiagnosticsParams), "[]", DisplayName = nameof(PublishDiagnosticsParams))]
	[DataRow(typeof(CapabilityUnregistrationParams), "[]", DisplayName = nameof(CapabilityUnregistrationParams))]
	[DataRow(typeof(LocationPayload[]), "5", DisplayName = nameof(LocationPayload) + "[]")]
	[DataRow(typeof(TextEditPayload[]), "[ null ]", DisplayName = nameof(TextEditPayload) + "[]")]
	[DataRow(typeof(WorkspaceDocumentChangePayload[]), "[ null ]", DisplayName = nameof(WorkspaceDocumentChangePayload) + "[]")]
	[DataRow(typeof(DiagnosticPayload[]), "[ null ]", DisplayName = nameof(DiagnosticPayload) + "[]")]
	[DataRow(typeof(WorkspaceDocumentDiagnosticReportPayload[]), "[ null ]", DisplayName = nameof(WorkspaceDocumentDiagnosticReportPayload) + "[]")]
	[DataRow(typeof(WorkspaceConfigurationItemPayload[]), "[ 42 ]", DisplayName = nameof(WorkspaceConfigurationItemPayload) + "[]")]
	[DataRow(typeof(CapabilityRegistrationPayload[]), "5", DisplayName = nameof(CapabilityRegistrationPayload) + "[]")]
	[DataRow(typeof(CapabilityUnregistrationPayload[]), "5", DisplayName = nameof(CapabilityUnregistrationPayload) + "[]")]
	[DataRow(typeof(FoldingRangePayload[]), "5", DisplayName = nameof(FoldingRangePayload) + "[]")]
	[DataRow(typeof(MessageActionItemPayload[]), "[ null ]", DisplayName = nameof(MessageActionItemPayload) + "[]")]
	[DataRow(typeof(CodeActionResponse), "[ 42 ]", DisplayName = nameof(CodeActionResponse))]
	[DataRow(typeof(DocumentSymbolResponse), "[ 42 ]", DisplayName = nameof(DocumentSymbolResponse))]
	[DataRow(typeof(SignatureHelpPayload), """{ "signatures": [ 42 ] }""", DisplayName = nameof(SignatureHelpPayload))]
	[DataRow(typeof(SignatureInformationPayload), "42", DisplayName = nameof(SignatureInformationPayload))]
	[DataRow(typeof(InlineCompletionResponse), "[ 42 ]", DisplayName = nameof(InlineCompletionResponse))]
	[DataRow(typeof(MarkupContentPayload), """{ "kind": "markdown" }""", DisplayName = nameof(MarkupContentPayload))]
	public void ForMessages_ReportsAMalformedPayloadToTheGivenLogger(Type payloadType, string malformedJson)
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		JsonSerializerOptions options = LspSerialization.ForMessages(logger);

		_ = JsonSerializer.Deserialize(malformedJson, payloadType, options);

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void ForMessages_WritesAHostObjectWithoutWireNamesInLowerCamelCase()
	{
		JsonSerializerOptions options = LspSerialization.ForMessages(new RecordingLogger());

		string json = JsonSerializer.Serialize(new { ProjectPath = "a", MaxItems = 3, Nested = new { IsEnabled = true } }, options);

		Assert.AreEqual("""{"projectPath":"a","maxItems":3,"nested":{"isEnabled":true}}""", json);
	}

	[TestMethod]
	public void ForMessages_WritesTheProtocolTypesAsThePayloadOptionsDo()
	{
		JsonSerializerOptions messages = LspSerialization.ForMessages(new RecordingLogger());
		JsonSerializerOptions payloads = LspSerialization.ForPayloads();

		var range = new RangePayload(new PositionPayload(1, 2), new PositionPayload(1, 5));

		object[] values =
		[
			new TextDocumentPositionParams(new TextDocumentIdentifier("file:///workspace/a.lua"), new PositionPayload(3, 4)),
			new CompletionItemPayload { Label = "print", Kind = CompletionItemKind.Function, InsertText = "print()" },
			new TextEditPayload(range, "replacement"),
			new DidChangeConfigurationParams(new { Example = new { MaxPreload = 4 } }),
			new InlayHintPayload { Position = new PositionPayload(0, 1), Kind = InlayHintKind.Type },
			new WorkspaceFolder("file:///workspace", "workspace"),
		];

		foreach (object value in values)
			Assert.AreEqual(JsonSerializer.Serialize(value, payloads), JsonSerializer.Serialize(value, messages), value.GetType().Name);
	}

	[TestMethod]
	public void ForMessages_WritesAnUnsetJsonElementMemberAsNullWhereForPayloadsThrows()
	{
		// A member that carries the converter itself (such as CodeActionPayload.Data) writes null under both sets.
		var value = new CapabilityRegistrationPayload("id", "workspace/didChangeWatchedFiles") { RegisterOptions = default(JsonElement) };

		string written = JsonSerializer.Serialize(value, LspSerialization.ForMessages(new RecordingLogger()));

		Assert.AreEqual("""{"id":"id","method":"workspace/didChangeWatchedFiles","registerOptions":null}""", written);
		Assert.ThrowsExactly<InvalidOperationException>(() => JsonSerializer.Serialize(value, LspSerialization.ForPayloads()));
	}

	[TestMethod]
	public void ForMessages_ReadsMemberNamesCaseInsensitively()
	{
		JsonSerializerOptions options = LspSerialization.ForMessages(new RecordingLogger());

		CapabilityUnregistrationPayload[]? payloads = JsonSerializer.Deserialize<CapabilityUnregistrationPayload[]>(
			""" [ { "ID": "1", "METHOD": "workspace/didChangeWatchedFiles" } ] """,
			options
		);

		Assert.IsNotNull(payloads);
		Assert.HasCount(1, payloads);
		Assert.AreEqual("1", payloads[0].Id);
		Assert.AreEqual("workspace/didChangeWatchedFiles", payloads[0].Method);
	}

	[TestMethod]
	public void ForMessages_ReturnsANewInstancePerCall() =>
		Assert.AreNotSame(LspSerialization.ForMessages(new RecordingLogger()), LspSerialization.ForMessages(new RecordingLogger()));

	[TestMethod]
	public void ForPayloads_UsesLowerCamelMemberNames()
	{
		JsonSerializerOptions options = LspSerialization.ForPayloads();

		Assert.AreEqual(JsonNamingPolicy.CamelCase, options.PropertyNamingPolicy);
		Assert.AreEqual("{\"triggerCharacter\":\"x\"}", JsonSerializer.Serialize(new { TriggerCharacter = "x" }, options));
	}

	[TestMethod]
	public void ForPayloads_ReturnsTheSharedInstance() => Assert.AreSame(LspSerialization.ForPayloads(), LspSerialization.ForPayloads());

	[TestMethod]
	public void ForPayloads_ReturnsAReadOnlyInstance()
	{
		JsonSerializerOptions options = LspSerialization.ForPayloads();

		Assert.IsTrue(options.IsReadOnly);
		Assert.ThrowsExactly<InvalidOperationException>(() => options.WriteIndented = true);
	}

	[TestMethod]
	public void ForPayloads_CopiedOptions_AreMutableAndLeaveTheSharedInstanceAlone()
	{
		var copy = new JsonSerializerOptions(LspSerialization.ForPayloads()) { WriteIndented = true };

		Assert.AreEqual(JsonNamingPolicy.CamelCase, copy.PropertyNamingPolicy);
		Assert.IsFalse(LspSerialization.ForPayloads().WriteIndented);
	}

	[TestMethod]
	public void ForMessages_NullLogger_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => LspSerialization.ForMessages(null!));
}
