using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>Pins the parameter schema generated for each shape of arguments a command can take.</summary>
[TestClass]
public sealed class CommandDescriptorSchemaTests
{
	private const string EmptyObjectSchema = """{"type":"object","additionalProperties":false}""";

	private static CommandDescriptor Describe<TArguments>() =>
		CommandDescriptor.Create<TArguments, int>("test.command", CommandKind.Query, (_, _, _) => Task.FromResult(0));

	private static JsonElement Member(JsonElement schema, string name) => schema.GetProperty("properties").GetProperty(name);

	private static string[] Required(JsonElement schema) =>
		schema.TryGetProperty("required", out JsonElement required) ? [.. required.EnumerateArray().Select(name => name.GetString()!)] : [];

	[TestMethod]
	public void ParameterSchema_OfARecordWithDescriptions_IsTheDocumentedExample()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => []);

		Assert.AreEqual(
			"""{"type":"object","properties":{"quarterTurns":{"type":"integer","description":"Quarter turns. A negative value turns clockwise."},"rooms":{"type":["array","null"],"items":{"type":"integer"},"default":null,"description":"Room ids. Omit to use the selected rooms."}},"required":["quarterTurns"],"additionalProperties":false}""",
			rotate.ParameterSchema.GetRawText()
		);
	}

	[TestMethod]
	public void ParameterSchema_ListsAsRequiredEachMemberWithoutADefault()
	{
		JsonElement schema = Describe<TestCommands.EveryShapeArguments>().ParameterSchema;

		Assert.AreSequenceEqual(["name", "direction", "origin", "count", "ratio", "visible", "tags", "weights"], Required(schema));
		Assert.IsFalse(Member(schema, "note").TryGetProperty("required", out _));
	}

	[TestMethod]
	public void ParameterSchema_OfARecordWhoseMembersAllHaveDefaults_ListsNoRequiredMember()
	{
		JsonElement schema = Describe<TestCommands.AllOptionalArguments>().ParameterSchema;

		Assert.IsEmpty(Required(schema));
		Assert.AreEqual(5, Member(schema, "margin").GetProperty("default").GetInt32());
		Assert.AreEqual(JsonValueKind.Null, Member(schema, "label").GetProperty("default").ValueKind);
	}

	[TestMethod]
	public void ParameterSchema_MarksNullableMembersAsNullable_AndTheOthersAsNonNullable()
	{
		JsonElement schema = Describe<TestCommands.EveryShapeArguments>().ParameterSchema;

		Assert.AreEqual("string", Member(schema, "name").GetProperty("type").GetString());
		Assert.AreEqual("""["string","null"]""", Member(schema, "note").GetProperty("type").GetRawText());
		Assert.AreEqual("""["object","null"]""", Member(schema, "target").GetProperty("type").GetRawText());
		Assert.AreEqual("""["integer","null"]""", Member(schema, "limit").GetProperty("type").GetRawText());
		Assert.AreEqual("object", Member(schema, "origin").GetProperty("type").GetString());
	}

	[TestMethod]
	public void ParameterSchema_TheRootAndTheElementsOfAListAreNonNullable()
	{
		JsonElement schema = Describe<TestCommands.EveryShapeArguments>().ParameterSchema;

		Assert.AreEqual("object", schema.GetProperty("type").GetString());
		Assert.AreEqual("string", Member(schema, "tags").GetProperty("items").GetProperty("type").GetString());
	}

	[TestMethod]
	public void ParameterSchema_OfAnEnum_ListsTheNamesTheBinderAccepts()
	{
		JsonElement schema = Describe<TestCommands.EveryShapeArguments>().ParameterSchema;

		Assert.AreEqual("""["nearest","farthest"]""", Member(schema, "direction").GetProperty("enum").GetRawText());
		Assert.AreEqual("farthest", Member(schema, "fallback").GetProperty("default").GetString());
	}

	[TestMethod]
	public void ParameterSchema_OfANestedRecord_IsAnObjectThatForbidsUnknownMembers()
	{
		JsonElement origin = Member(Describe<TestCommands.EveryShapeArguments>().ParameterSchema, "origin");

		Assert.AreEqual(JsonValueKind.False, origin.GetProperty("additionalProperties").ValueKind);
		Assert.AreSequenceEqual(["x", "y"], Required(origin));
	}

	[TestMethod]
	public void ParameterSchema_OfADictionary_DescribesItsValues()
	{
		JsonElement weights = Member(Describe<TestCommands.EveryShapeArguments>().ParameterSchema, "weights");

		Assert.AreEqual("object", weights.GetProperty("type").GetString());
		Assert.AreEqual("integer", weights.GetProperty("additionalProperties").GetProperty("type").GetString());
	}

	[TestMethod]
	public void ParameterSchema_TakesTheDescriptionOfTheRecord()
	{
		JsonElement schema = Describe<TestCommands.EveryShapeArguments>().ParameterSchema;

		Assert.AreEqual("Every kind of member the schema covers.", schema.GetProperty("description").GetString());
	}

	[TestMethod]
	public void ParameterSchema_OfAClassWithRequiredMembers_ListsThemAndTheirDescriptions()
	{
		JsonElement schema = Describe<TestCommands.ClassArguments>().ParameterSchema;

		Assert.AreSequenceEqual(["title"], Required(schema));
		Assert.AreEqual("The title.", Member(schema, "title").GetProperty("description").GetString());
		Assert.AreEqual("""["string","null"]""", Member(schema, "subtitle").GetProperty("type").GetRawText());
	}

	[TestMethod]
	public void ParameterSchema_OfARecordWrittenWithoutNullableAnnotations_LeavesItsMembersNullable()
	{
		JsonElement schema = Describe<TestObliviousCommands.Arguments>().ParameterSchema;

		// The record is the root, so it reads as an object; a member the compiler could not annotate may be null, so the schema says so.
		Assert.AreEqual("object", schema.GetProperty("type").GetString());
		Assert.AreEqual("""["string","null"]""", Member(schema, "name").GetProperty("type").GetRawText());
		Assert.AreSequenceEqual(["name", "ids"], Required(schema));
	}

	[TestMethod]
	public async Task ParameterSchema_ListsAsRequiredANullableMemberWithoutADefault_AndBindingAgrees()
	{
		CommandDescriptor descriptor = Describe<TestCommands.NullableWithoutDefaultArguments>();

		Assert.AreSequenceEqual(["count", "rooms"], Required(descriptor.ParameterSchema));
		Assert.AreEqual("""["array","null"]""", Member(descriptor.ParameterSchema, "rooms").GetProperty("type").GetRawText());

		var runner = new CommandRunner(new CommandCatalog([descriptor]));

		CommandRunResult omitted = await runner.RunAsync(TestCommands.Request("test.command", """{"count":1}"""));
		CommandRunResult explicitNull = await runner.RunAsync(TestCommands.Request("test.command", """{"count":1,"rooms":null}"""));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, omitted.Outcome);
		Assert.IsNotNull(omitted.Message);
		Assert.Contains("rooms", omitted.Message);
		Assert.AreEqual(CommandRunOutcome.Completed, explicitNull.Outcome);
	}

	[TestMethod]
	public void ParameterSchema_ADescriptionOnAPositionalParameterWithNoPropertyTarget_BecomesTheDescriptionOfTheMember()
	{
		JsonElement schema = Describe<ParameterDescriptionArguments>().ParameterSchema;

		Assert.AreEqual("Quarter turns.", Member(schema, "turns").GetProperty("description").GetString());
		Assert.AreEqual("Where to turn.", Member(schema, "where").GetProperty("description").GetString());
		Assert.AreEqual("Which one wins.", Member(schema, "both").GetProperty("description").GetString());
		Assert.IsFalse(Member(schema, "none").TryGetProperty("description", out _));
	}

	[TestMethod]
	public void ParameterSchema_OfAMemberWithAConverterOfItsOwn_IsUnconstrainedButKeepsItsDescription()
	{
		JsonElement schema = Describe<TestCommands.ConverterArguments>().ParameterSchema;

		Assert.AreEqual("""{"description":"The name."}""", Member(schema, "name").GetRawText());
		Assert.AreEqual("integer", Member(schema, "count").GetProperty("type").GetString());
	}

	[TestMethod]
	public void ParameterSchema_OfACommandWithNoArguments_IsAnObjectWithNoMembers()
	{
		CommandDescriptor withResult = TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1));
		CommandDescriptor withoutResult = CommandDescriptor.CreateWithoutResult("window.show", CommandKind.Interactive, (_, _) => Task.CompletedTask);

		Assert.AreEqual(EmptyObjectSchema, withResult.ParameterSchema.GetRawText());
		Assert.AreEqual(EmptyObjectSchema, withoutResult.ParameterSchema.GetRawText());
	}

	[TestMethod]
	public void ParameterSchema_OfARecordWithNoMembers_IsAnObjectWithNoMembers()
	{
		Assert.AreEqual(EmptyObjectSchema, Describe<NothingToSay>().ParameterSchema.GetRawText());
	}

	[TestMethod]
	public void ParameterSchema_OfAPreset_IsAnObjectWithNoMembers()
	{
		CommandDescriptor preset = CommandDescriptor.Preset("rooms.rotateClockwise", TestCommands.Rotate(() => []), new TestCommands.RotateRoomsArguments(-1));

		Assert.AreEqual(EmptyObjectSchema, preset.ParameterSchema.GetRawText());
	}

	[TestMethod]
	public void ParameterSchema_SurvivesWithTitleAndWithCategory()
	{
		CommandDescriptor rotate = TestCommands.Rotate(() => []);

		Assert.AreEqual(rotate.ParameterSchema.GetRawText(), rotate.WithTitle("Rotate").WithCategory("Rooms").ParameterSchema.GetRawText());
	}


	[TestMethod]
	public async Task ParameterSchema_NamesExactlyTheMembersTheBinderAccepts()
	{
		CommandDescriptor descriptor = CommandDescriptor.Create<TestCommands.EveryShapeArguments, int>(
			"test.every",
			CommandKind.Query,
			(_, _, _) => Task.FromResult(0)
		);

		string[] names = [.. descriptor.ParameterSchema.GetProperty("properties").EnumerateObject().Select(member => member.Name)];

		Assert.HasCount(12, names);

		// A JSON object that gives every named member a fitting value binds, and a thirteenth member does not.
		const string every =
			"""{"name":"n","direction":"nearest","origin":{"x":1,"y":2},"count":3,"ratio":0.5,"visible":true,"tags":["a"],"weights":{"w":1},"note":"x","fallback":"nearest","target":{"x":1,"y":2},"limit":4}""";

		var runner = new CommandRunner(new CommandCatalog([descriptor]));

		CommandRunResult ok = await runner.RunAsync(TestCommands.Request("test.every", every));
		CommandRunResult extra = await runner.RunAsync(TestCommands.Request("test.every", every.TrimEnd('}') + ",\"extra\":1}"));

		foreach (string name in names)
			Assert.Contains($"\"{name}\"", every, $"The sample gives no value for the schema member {name}.");

		Assert.AreEqual(CommandRunOutcome.Completed, ok.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, extra.Outcome);
	}

	private sealed record NothingToSay;

	private sealed record ParameterDescriptionArguments(
		[System.ComponentModel.Description("Quarter turns.")] int Turns,
		[property: System.ComponentModel.Description("Where to turn.")] string Where,
		[System.ComponentModel.Description("The parameter loses.")] [property: System.ComponentModel.Description("Which one wins.")] string Both,
		string None
	);
}
