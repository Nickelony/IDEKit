using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CodeActionContextPayloadTests
{
	[TestMethod]
	public void Serialize_WithoutATriggerKind_OmitsTheMember()
	{
		string json = JsonSerializer.Serialize(new CodeActionContextPayload([]));
		Assert.AreEqual("""{"diagnostics":[]}""", json);
	}

	[TestMethod]
	[DataRow(CodeActionTriggerKind.Invoked, 1)]
	[DataRow(CodeActionTriggerKind.Automatic, 2)]
	public void Serialize_WritesTheTriggerKindAsTheProtocolNumber(CodeActionTriggerKind triggerKind, int expectedNumber)
	{
		string json = JsonSerializer.Serialize(new CodeActionContextPayload([], Only: ["quickfix"]) { TriggerKind = triggerKind });
		Assert.AreEqual($$"""{"diagnostics":[],"only":["quickfix"],"triggerKind":{{expectedNumber}}}""", json);
	}

	[TestMethod]
	public void Deserialize_KeepsAnUnknownTriggerKindAsAnUnnamedValue()
	{
		CodeActionContextPayload context = JsonSerializer.Deserialize<CodeActionContextPayload>("""{ "diagnostics": [], "triggerKind": 9 }""");
		Assert.AreEqual((CodeActionTriggerKind)9, context.TriggerKind);
	}
}
