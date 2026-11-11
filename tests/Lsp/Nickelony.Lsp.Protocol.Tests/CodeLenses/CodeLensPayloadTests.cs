using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CodeLensPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRangeTheCommandAndTheData()
	{
		CodeLensPayload[] lenses = WireJsonTestHelpers.Deserialize<CodeLensPayload[]>(
			"""
			[
			  {
			    "range": { "start": { "line": 2, "character": 6 }, "end": { "line": 2, "character": 6 } },
			    "command": { "title": "3 references", "command": "show.references", "arguments": [ 4 ] },
			    "data": { "id": 17 }
			  }
			]
			"""
		);

		CodeLensPayload lens = Assert.ContainsSingle(lenses);

		Assert.AreEqual(new RangePayload(new PositionPayload(2, 6), new PositionPayload(2, 6)), lens.Range);
		Assert.AreEqual("3 references", lens.Command?.Title);
		Assert.AreEqual("show.references", lens.Command?.Command);
		Assert.AreEqual(17, lens.Data?.GetProperty("id").GetInt32());
	}

	[TestMethod]
	public void Deserialize_ALensWithoutARangeOrACommand_KeepsThemNullInsteadOfFailingTheResponse()
	{
		CodeLensPayload[] lenses = WireJsonTestHelpers.Deserialize<CodeLensPayload[]>("""[ { "data": 3 }, { "command": null } ]""");

		Assert.HasCount(2, lenses);
		Assert.IsNull(lenses[0].Range);
		Assert.IsNull(lenses[0].Command);
		Assert.AreEqual(3, lenses[0].Data?.GetInt32());
	}

	[TestMethod]
	public void Serialize_ALensGoesBackToTheServerAsItWasSent()
	{
		CodeLensPayload lens = WireJsonTestHelpers.Deserialize<CodeLensPayload>(
			"""{ "range": { "start": { "line": 1, "character": 2 }, "end": { "line": 1, "character": 2 } }, "data": { "id": 17 } }"""
		);

		JsonElement element = JsonSerializer.SerializeToElement(lens);

		Assert.AreEqual(17, element.GetProperty("data").GetProperty("id").GetInt32());
		Assert.IsFalse(element.TryGetProperty("command", out _));
	}

	[TestMethod]
	public void Serialize_CodeLensParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(new CodeLensParams(new TextDocumentIdentifier("file:///workspace/test.ext")));
		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
	}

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

		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>($$"""{ "codeLensProvider": {{json}}, "hoverProvider": true }""");

		Assert.AreEqual(capability, capabilities.CodeLensProvider ?? default);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
