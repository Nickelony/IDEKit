using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandRunResultTests
{
	private static JsonElement Parse(string json)
	{
		using var document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}

	[TestMethod]
	public void Constructor_KeepsItsPartsAndStartsWithNoAttachments()
	{
		var cause = new InvalidOperationException("The room table is corrupt.");

		var result = new CommandRunResult(outcome: CommandRunOutcome.Failed, value: Parse("1"), message: "It failed.", exception: cause);

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreEqual("1", result.Value?.GetRawText());
		Assert.AreEqual("It failed.", result.Message);
		Assert.AreSame(cause, result.Exception);
		Assert.IsEmpty(result.Attachments);
		Assert.IsNull(new CommandRunResult(CommandRunOutcome.Completed).Value);
	}

	[TestMethod]
	public void Equals_TwoResultsWithTheSameAnswer_AreTwoResultsAndNeverEqualByValue()
	{
		var first = new CommandRunResult(CommandRunOutcome.Completed, Parse("""{"rooms":[1]}"""));
		var second = new CommandRunResult(CommandRunOutcome.Completed, Parse("""{"rooms":[1]}"""));

		Assert.AreNotEqual(first, second);
		Assert.IsTrue(first.Equals(first));
		Assert.AreEqual(first.Value?.GetRawText(), second.Value?.GetRawText());
	}

	[TestMethod]
	public void ReadValue_ReadsTheAnswerWithTheRulesThatWroteIt()
	{
		var result = new CommandRunResult(CommandRunOutcome.Completed, Parse("""{"roomId":7,"direction":"farthest"}"""));

		Answer? answer = result.ReadValue<Answer>();

		Assert.AreEqual(new Answer(7, TestCommands.Direction.Farthest), answer);
	}

	[TestMethod]
	public void ReadValue_ARunWithNoAnswer_IsDefault()
	{
		Assert.IsNull(new CommandRunResult(CommandRunOutcome.Unavailable, message: "No.").ReadValue<Answer>());
		Assert.AreEqual(0, new CommandRunResult(CommandRunOutcome.Completed).ReadValue<int>());
	}

	[TestMethod]
	public void ReadValue_AJsonNullAnswer_IsDefault() =>
		Assert.IsNull(new CommandRunResult(CommandRunOutcome.Completed, Parse("null")).ReadValue<Answer>());

	[TestMethod]
	public void ReadValue_AnAnswerThatLacksARequiredMember_ThrowsWhereADefaultDeserializeGivesZero()
	{
		JsonElement partial = Parse("""{"label":"north"}""");
		var result = new CommandRunResult(CommandRunOutcome.Completed, partial);

		Assert.AreEqual(
			0,
			partial.Deserialize<Labeled>(new JsonSerializerOptions(JsonSerializerDefaults.Web))?.RoomId,
			"A default read returns the wrong answer silently."
		);

		Assert.ThrowsExactly<JsonException>(result.ReadValue<Labeled>);
	}

	[TestMethod]
	public void ReadValue_AnEnumWrittenAsANumber_Throws()
	{
		var result = new CommandRunResult(CommandRunOutcome.Completed, Parse("""{"roomId":7,"direction":1}"""));
		Assert.ThrowsExactly<JsonException>(result.ReadValue<Answer>);
	}

	[TestMethod]
	public async Task ReadValue_TheAnswerOfARun_ComesBackAsTheRecordTheHandlerReturned()
	{
		var runner = new CommandRunner(
			new CommandCatalog([
				CommandDescriptor.Create<Answer>(
					"rooms.pick",
					CommandKind.Query,
					(_, _) => Task.FromResult(new Answer(4, TestCommands.Direction.Nearest))
				),
			])
		);

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest("rooms.pick"));

		Assert.AreEqual(new Answer(4, TestCommands.Direction.Nearest), result.ReadValue<Answer>());
	}

	private sealed record Answer(int RoomId, TestCommands.Direction Direction);

	private sealed record Labeled(int RoomId, string Label);
}
