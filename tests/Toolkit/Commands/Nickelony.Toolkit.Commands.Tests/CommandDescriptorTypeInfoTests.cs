using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// Pins the overloads that read the argument and result types from a source-generated context, and the schema
/// of an answer.
/// </summary>
[TestClass]
public sealed partial class CommandDescriptorTypeInfoTests
{
	/// <summary>The arguments of the command, with a member that has a default and a described one.</summary>
	public sealed record MoveArguments(
		[property: System.ComponentModel.Description("The room to move to.")] int Room,
		string Label = "start",
		bool Fast = false
	);

	/// <summary>The answer of the command.</summary>
	public sealed record MoveResult(int Room, string Label);

	[JsonSourceGenerationOptions(
		PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		NumberHandling = JsonNumberHandling.Strict,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
		RespectNullableAnnotations = true,
		RespectRequiredConstructorParameters = true
	)]
	[JsonSerializable(typeof(MoveArguments))]
	[JsonSerializable(typeof(MoveResult))]
	[JsonSerializable(typeof(int))]
	private sealed partial class MoveContext : JsonSerializerContext;

	private static CommandDescriptor ReflectionMove()
	{
		return CommandDescriptor.Create<MoveArguments, MoveResult>(
			"move",
			CommandKind.Action,
			(arguments, _, _) => Task.FromResult(new MoveResult(arguments.Room, arguments.Label))
		);
	}

	private static CommandDescriptor GeneratedMove()
	{
		return CommandDescriptor.Create(
			id: "move",
			kind: CommandKind.Action,
			argumentsInfo: MoveContext.Default.MoveArguments,
			resultInfo: MoveContext.Default.MoveResult,
			handlerAsync: (arguments, _, _) => Task.FromResult(new MoveResult(arguments.Room, arguments.Label))
		);
	}

	[TestMethod]
	public async Task Create_WithTypeInfo_RunsTheCommandThroughTheContext()
	{
		var runner = new CommandRunner(new CommandCatalog([GeneratedMove()]));

		CommandRunResult result = await runner.RunAsync(CommandRunRequest.Create("move", new MoveArguments(Room: 4, Label: "gate")));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("""{"room":4,"label":"gate"}""", result.Value?.GetRawText());
		Assert.AreEqual(new MoveResult(4, "gate"), result.ReadValue<MoveResult>());
	}

	[TestMethod]
	public async Task Create_WithTypeInfo_BindsWithTheRulesOfTheContext()
	{
		var runner = new CommandRunner(new CommandCatalog([GeneratedMove()]));

		CommandRunResult unknown = await runner.RunAsync(new CommandRunRequest("move", JsonDocument.Parse("""{"room":1,"hue":"red"}""").RootElement));
		CommandRunResult text = await runner.RunAsync(new CommandRunRequest("move", JsonDocument.Parse("""{"room":"1"}""").RootElement));
		CommandRunResult missing = await runner.RunAsync(new CommandRunRequest("move", null));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, unknown.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, text.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, missing.Outcome);
	}

	[TestMethod]
	public void Create_WithTypeInfo_ProducesTheSchemasOfTheReflectionOverload()
	{
		CommandDescriptor reflection = ReflectionMove();
		CommandDescriptor generated = GeneratedMove();

		Assert.AreEqual(reflection.ParameterSchema.GetRawText(), generated.ParameterSchema.GetRawText());
		Assert.AreEqual(reflection.ResultSchema?.GetRawText(), generated.ResultSchema?.GetRawText());
		Assert.IsNotNull(generated.ResultSchema);
	}

	[TestMethod]
	public async Task Create_WithTypeInfoAndNoArguments_AnswersThroughTheContext()
	{
		var command = CommandDescriptor.Create(
			id: "count",
			kind: CommandKind.Query,
			resultInfo: MoveContext.Default.Int32,
			handlerAsync: (_, _) => Task.FromResult(7)
		);

		var runner = new CommandRunner(new CommandCatalog([command]));

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest("count", null));

		Assert.AreEqual("7", result.Value?.GetRawText());
		Assert.AreEqual("""{"type":"integer"}""", command.ResultSchema?.GetRawText());

		Assert.AreEqual(
			CommandDescriptor.Create<int>("count", CommandKind.Query, (_, _) => Task.FromResult(7)).ResultSchema?.GetRawText(),
			command.ResultSchema?.GetRawText()
		);
	}

	[TestMethod]
	public void Create_WithTypeInfo_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			CommandDescriptor.Create<MoveArguments, MoveResult>(
				id: "move",
				kind: CommandKind.Action,
				argumentsInfo: null!,
				resultInfo: MoveContext.Default.MoveResult,
				handlerAsync: (_, _, _) => Task.FromResult(new MoveResult(0, ""))
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			CommandDescriptor.Create(
				id: "move",
				kind: CommandKind.Action,
				argumentsInfo: MoveContext.Default.MoveArguments,
				resultInfo: null!,
				handlerAsync: (_, _, _) => Task.FromResult(new MoveResult(0, ""))
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			CommandDescriptor.Create(id: "count", kind: CommandKind.Query, resultInfo: null!, handlerAsync: (_, _) => Task.FromResult(1))
		);
	}

	[TestMethod]
	public void Create_WithTypeInfoOfANonObjectArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<int, int>(
				id: "move",
				kind: CommandKind.Action,
				argumentsInfo: MoveContext.Default.Int32,
				resultInfo: MoveContext.Default.Int32,
				handlerAsync: (_, _, _) => Task.FromResult(1)
			)
		);
	}

	[TestMethod]
	public void ResultSchema_OfACommandWithoutAResult_IsNull()
	{
		var command = CommandDescriptor.CreateWithoutResult("reset", CommandKind.Action, (_, _) => Task.CompletedTask);
		Assert.IsNull(command.ResultSchema);
	}

	[TestMethod]
	public void ResultSchema_OfADescribedRecord_ListsItsMembersAndDescriptions()
	{
		var command = CommandDescriptor.Create<DescribedResult>("info", CommandKind.Query, (_, _) => Task.FromResult(new DescribedResult(1)));

		Assert.AreEqual(
			"""{"type":"object","properties":{"rooms":{"type":"integer","description":"How many rooms the level has."}},"required":["rooms"],"additionalProperties":false}""",
			command.ResultSchema?.GetRawText()
		);
	}

	[TestMethod]
	public void ResultSchema_OfAPreset_IsTheSchemaOfItsTarget()
	{
		var preset = CommandDescriptor.Preset("move.start", ReflectionMove(), new MoveArguments(Room: 1));
		Assert.AreEqual(ReflectionMove().ResultSchema?.GetRawText(), preset.ResultSchema?.GetRawText());
	}

	public sealed record DescribedResult([property: System.ComponentModel.Description("How many rooms the level has.")] int Rooms);
}
