namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandInvalidArgumentsExceptionTests
{
	[TestMethod]
	public void Constructor_CarriesTheReasonAsItsMessage()
	{
		var exception = new CommandInvalidArgumentsException("Room 99 does not exist.");
		Assert.AreEqual("Room 99 does not exist.", exception.Message);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_ABlankReason_Throws(string reason) =>
		Assert.ThrowsExactly<ArgumentException>(() => new CommandInvalidArgumentsException(reason));

	[TestMethod]
	public void Constructor_ANullReason_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new CommandInvalidArgumentsException(null!));

	[TestMethod]
	public void Constructor_WithAnInnerException_KeepsTheCauseAndTheReason()
	{
		var cause = new KeyNotFoundException("99");

		var exception = new CommandInvalidArgumentsException("Room 99 does not exist.", cause);

		Assert.AreEqual("Room 99 does not exist.", exception.Message);
		Assert.AreSame(cause, exception.InnerException);
		Assert.IsNull(new CommandInvalidArgumentsException("Room 99 does not exist.", null).InnerException);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_WithAnInnerExceptionAndABlankReason_Throws(string reason) =>
		Assert.ThrowsExactly<ArgumentException>(() => new CommandInvalidArgumentsException(reason, new KeyNotFoundException()));

	[TestMethod]
	public async Task Run_AHandlerThatRejectsAnArgumentThatBound_EndsAsInvalidArgumentsWithTheReason()
	{
		int handlerRuns = 0;

		var runner = new CommandRunner(
			new CommandCatalog([
				CommandDescriptor.Create<TestCommands.RotateRoomsArguments, int>(
					"rooms.rotate",
					CommandKind.Action,

					(arguments, _, _) =>
					{
						handlerRuns++;
						throw new CommandInvalidArgumentsException($"Room {arguments.Rooms![0]} does not exist.");
					}
				),
			])
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[99]}"""));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.AreEqual("Room 99 does not exist.", result.Message);
		Assert.IsNull(result.Exception);
		Assert.AreEqual(1, handlerRuns, "The arguments bound, so the handler ran and rejected one.");
	}

	[TestMethod]
	public async Task Run_AHandlerThatRejectsAnArgumentWithACause_ReportsTheCauseAsTheException()
	{
		var cause = new KeyNotFoundException("99");

		var runner = new CommandRunner(
			new CommandCatalog([
				CommandDescriptor.Create<int>(
					"rooms.list",
					CommandKind.Query,
					(_, _) => throw new CommandInvalidArgumentsException("Room 99 does not exist.", cause)
				),
			])
		);

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest("rooms.list"));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.AreSame(cause, result.Exception);
	}

	[TestMethod]
	public async Task Run_AHandlerThatThrowsAnyOtherException_StillEndsAsFailed()
	{
		var runner = new CommandRunner(
			new CommandCatalog([
				CommandDescriptor.Create<int>(
					"rooms.list",
					CommandKind.Query,
					(_, _) => throw new ArgumentException("Room 99 does not exist.")
				),
			])
		);

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest("rooms.list"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreEqual("Room 99 does not exist.", result.Message);
		Assert.IsInstanceOfType<ArgumentException>(result.Exception);
	}
}
