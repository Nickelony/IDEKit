using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed partial class CommandRunRequestTests
{
	[TestMethod]
	public void Constructor_KeepsTheIdAndHasNoArgumentsByDefault()
	{
		var request = new CommandRunRequest("rooms.rotate");

		Assert.AreEqual("rooms.rotate", request.CommandId);
		Assert.IsNull(request.Arguments);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_ABlankId_Throws(string id)
	{
		Assert.ThrowsExactly<ArgumentException>(() => new CommandRunRequest(id));
	}

	[TestMethod]
	public void Constructor_ANullId_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandRunRequest(null!));
	}

	[TestMethod]
	[DataRow("rooms\u0007rotate")]
	[DataRow("rooms.rotate\u007f")]
	[DataRow("rooms\trotate")]
	public void Constructor_AnIdWithAControlCharacterOrWhitespace_Throws(string id)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new CommandRunRequest(id));

		Assert.AreEqual("commandId", exception.ParamName);
	}

	[TestMethod]
	public void Create_AnIdWithAControlCharacter_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => CommandRunRequest.Create("rooms\u0001", new TestCommands.RoomList([])));
	}

	[TestMethod]
	public void Constructor_AnIdWithNonAsciiLetters_PrintsAsItIsAndParsesBack()
	{
		var request = new CommandRunRequest("räume.drehen");

		Assert.AreEqual("räume.drehen", request.ToString());
		Assert.IsTrue(CommandRunRequest.TryParse(request.ToString(), out CommandRunRequest? parsed, out _));
		Assert.AreEqual(request, parsed);
	}

	[TestMethod]
	public void Constructor_KeepsACopyOfTheArgumentsThatOutlivesTheirDocument()
	{
		CommandRunRequest request;

		using (var document = JsonDocument.Parse("""{"quarterTurns":1}"""))
			request = new CommandRunRequest("rooms.rotate", document.RootElement);

		Assert.AreEqual("""{"quarterTurns":1}""", request.Arguments?.GetRawText());
	}

	[TestMethod]
	public void Create_WritesTheRecordWithTheRulesTheRunnerBindsWith()
	{
		CommandRunRequest request = CommandRunRequest.Create(
			"rooms.rotate",
			new TestCommands.RotateRoomsArguments(-1, [12, 13])
		);

		Assert.AreEqual("rooms.rotate", request.CommandId);
		Assert.AreEqual("""{"quarterTurns":-1,"rooms":[12,13]}""", request.Arguments?.GetRawText());
	}

	[TestMethod]
	public void Create_WritesEnumsAsStrings()
	{
		CommandRunRequest request = CommandRunRequest.Create("view.face", new EnumArguments(TestCommands.Direction.Farthest));

		Assert.AreEqual("""{"direction":"farthest"}""", request.Arguments?.GetRawText());
	}

	[TestMethod]
	public void Create_NullArguments_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandRunRequest.Create<TestCommands.RotateRoomsArguments>("rooms.rotate", null!));
	}

	[TestMethod]
	public void Create_ABlankId_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => CommandRunRequest.Create(" ", new TestCommands.RoomList([])));
	}

	private sealed record EnumArguments(TestCommands.Direction Direction);
}
