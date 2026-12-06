using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>
/// Pins the position-preserving binding of <c>workspace/configuration</c> request items:
/// a <see langword="null"/> or malformed entry keeps its slot as a malformed placeholder so later entries stay aligned
/// with the request.
/// </summary>
[TestClass]
public sealed class WorkspaceConfigurationItemsJsonConverterTests
{
	private static readonly JsonSerializerOptions s_options = new() { Converters = { new WorkspaceConfigurationItemsJsonConverter(null) } };

	[TestMethod]
	public void Deserialize_NullAndMalformedEntries_KeepTheirPositions()
	{
		WorkspaceConfigurationItemPayload[]? items = JsonSerializer.Deserialize<WorkspaceConfigurationItemPayload[]>(
			""" [{"section":"Editor"}, null, {"section":123}, {"section":"Editor.fonts"}] """,
			s_options
		);

		Assert.IsNotNull(items);
		Assert.HasCount(4, items);
		Assert.AreEqual("Editor", items[0].Section);
		Assert.IsFalse(items[0].IsMalformed);
		Assert.IsTrue(items[1].IsMalformed);
		Assert.IsTrue(items[2].IsMalformed);
		Assert.AreEqual("Editor.fonts", items[3].Section);
		Assert.IsFalse(items[3].IsMalformed);
	}

	[TestMethod]
	public void Deserialize_AScopeUri_IsKeptOnItsItem()
	{
		WorkspaceConfigurationItemPayload[]? items = JsonSerializer.Deserialize<WorkspaceConfigurationItemPayload[]>(
			""" [{"section":"Editor","scopeUri":"file:///a.cs"}, {"section":"Editor"}, {"scopeUri":"file:///b.cs"}, {"section":"x","scopeUri":7}] """,
			s_options
		);

		Assert.IsNotNull(items);
		Assert.AreEqual("file:///a.cs", items[0].ScopeUri);
		Assert.IsNull(items[1].ScopeUri);
		Assert.AreEqual("file:///b.cs", items[2].ScopeUri);
		Assert.IsNull(items[2].Section);
		Assert.IsNull(items[3].ScopeUri);
	}

	[TestMethod]
	public void Serialize_AScopeUri_IsWrittenAndANullOneIsOmitted()
	{
		Assert.AreEqual(
			"""{"section":"Editor","scopeUri":"file:///a.cs"}""",
			JsonSerializer.Serialize(new WorkspaceConfigurationItemPayload("Editor") { ScopeUri = "file:///a.cs" })
		);

		Assert.AreEqual("""{"section":"Editor"}""", JsonSerializer.Serialize(new WorkspaceConfigurationItemPayload("Editor")));
	}

	[TestMethod]
	public void Serialize_AMalformedPlaceholder_WritesOnlyTheSection() =>
		Assert.AreEqual("""{"section":null}""", JsonSerializer.Serialize(new WorkspaceConfigurationItemPayload(Section: null) { IsMalformed = true }));

	[TestMethod]
	public void Item_KeepsTheMalformedFlagOutOfItsPositionalList()
	{
		var plain = new WorkspaceConfigurationItemPayload("Editor");
		var flagged = plain with { IsMalformed = true };

		Type type = typeof(WorkspaceConfigurationItemPayload);

		// The flag is an init member beside the positional section, so the deconstruction and the constructor name the section alone.
		Assert.HasCount(1, type.GetMethod("Deconstruct")!.GetParameters());
		Assert.HasCount(1, type.GetConstructors().Single(constructor => constructor.GetParameters().Length > 0).GetParameters());

		Assert.IsFalse(plain.IsMalformed);
		Assert.IsTrue(flagged.IsMalformed);
		Assert.AreNotEqual(plain, flagged);
	}

	[TestMethod]
	public void Deserialize_ObjectWithoutSection_RequestsTheRootAsNotMalformed()
	{
		WorkspaceConfigurationItemPayload[]? items = JsonSerializer.Deserialize<WorkspaceConfigurationItemPayload[]>("[{}]", s_options);

		Assert.IsNotNull(items);
		Assert.HasCount(1, items);
		Assert.IsNull(items[0].Section);
		Assert.IsFalse(items[0].IsMalformed);
	}

	[TestMethod]
	public void Deserialize_SectionNameWithDifferentCasing_IsMatchedCaseInsensitively()
	{
		WorkspaceConfigurationItemPayload[]? items = JsonSerializer.Deserialize<WorkspaceConfigurationItemPayload[]>(
			""" [{"SECTION":"Editor.fonts"}] """,
			s_options
		);

		Assert.IsNotNull(items);
		Assert.HasCount(1, items);
		Assert.AreEqual("Editor.fonts", items[0].Section);
		Assert.IsFalse(items[0].IsMalformed);
	}

	[TestMethod]
	public void Deserialize_NonArrayRoot_DegradesToAnEmptyCollection()
	{
		WorkspaceConfigurationItemPayload[]? items = JsonSerializer.Deserialize<WorkspaceConfigurationItemPayload[]>("{\"items\":[]}", s_options);

		Assert.IsNotNull(items);
		Assert.IsEmpty(items);
	}
}
