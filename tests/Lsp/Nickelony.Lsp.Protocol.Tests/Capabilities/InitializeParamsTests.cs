using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class InitializeParamsTests
{
	private static InitializeParams Create(int? processId = 1) =>
		new(processId, InitializationOptions: null, RootUri: null, WorkspaceFolders: null, Capabilities: []);

	[TestMethod]
	public void ProcessId_WhenNull_IsWrittenAsAJsonNull()
	{
		JsonElement wire = JsonSerializer.SerializeToElement(Create(processId: null));

		Assert.IsTrue(wire.TryGetProperty("processId", out JsonElement processId));
		Assert.AreEqual(JsonValueKind.Null, processId.ValueKind);
	}

	[TestMethod]
	public void ProcessId_WhenSet_IsWrittenAsANumber()
	{
		JsonElement wire = JsonSerializer.SerializeToElement(Create(processId: 4242));
		Assert.AreEqual(4242, wire.GetProperty("processId").GetInt32());
	}

	[TestMethod]
	public void ExtensionData_WritesEachEntryBesideTheModeledMembers()
	{
		InitializeParams parameters = Create() with
		{
			ExtensionData = new Dictionary<string, JsonElement>
			{
				["workDoneToken"] = JsonSerializer.SerializeToElement("init-1"),
				["rootPath"] = JsonSerializer.SerializeToElement("/work"),
			},
		};

		JsonElement wire = JsonSerializer.SerializeToElement(parameters);

		Assert.AreEqual("init-1", wire.GetProperty("workDoneToken").GetString());
		Assert.AreEqual("/work", wire.GetProperty("rootPath").GetString());
		Assert.AreEqual(1, wire.GetProperty("processId").GetInt32());
		Assert.AreEqual(JsonValueKind.Object, wire.GetProperty("capabilities").ValueKind);
	}

	[TestMethod]
	public void ExtensionData_WhenNull_AddsNoMember()
	{
		JsonElement wire = JsonSerializer.SerializeToElement(Create());
		string[] names = [.. wire.EnumerateObject().Select(property => property.Name)];

		Assert.AreSequenceEqual(
			["processId", "initializationOptions", "rootUri", "workspaceFolders", "capabilities"],
			names,
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public void ExtensionData_ReadsAMemberThatNoPropertyNames()
	{
		InitializeParams parameters = JsonSerializer.Deserialize<InitializeParams>(
			"""{ "processId": null, "capabilities": {}, "workDoneToken": "init-1" }"""
		);

		Assert.IsNull(parameters.ProcessId);
		Assert.IsNotNull(parameters.ExtensionData);
		Assert.AreEqual("init-1", parameters.ExtensionData["workDoneToken"].GetString());
	}
}
