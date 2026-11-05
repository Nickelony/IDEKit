namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandUnavailableExceptionTests
{
	[TestMethod]
	public void Constructor_CarriesTheReasonAsItsMessage()
	{
		var exception = new CommandUnavailableException("No rooms are selected.");
		Assert.AreEqual("No rooms are selected.", exception.Message);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_ABlankReason_Throws(string reason) =>
		Assert.ThrowsExactly<ArgumentException>(() => new CommandUnavailableException(reason));

	[TestMethod]
	public void Constructor_ANullReason_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new CommandUnavailableException(null!));

	[TestMethod]
	public void Constructor_WithAnInnerException_KeepsTheCauseAndTheReason()
	{
		var cause = new IOException("The disk is full.");

		var exception = new CommandUnavailableException("Save failed.", cause);

		Assert.AreEqual("Save failed.", exception.Message);
		Assert.AreSame(cause, exception.InnerException);
		Assert.IsNull(new CommandUnavailableException("Save failed.", null).InnerException);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_WithAnInnerExceptionAndABlankReason_Throws(string reason) =>
		Assert.ThrowsExactly<ArgumentException>(() => new CommandUnavailableException(reason, new IOException()));

	[TestMethod]
	public async Task Run_AnUnavailableHandlerWithACause_ReportsTheReasonAndTheCauseAsTheException()
	{
		var cause = new IOException("The disk is full.");

		var runner = new CommandRunner(
			new CommandCatalog([
				CommandDescriptor.Create<int>(
					"file.save",
					CommandKind.Action,
					(_, _) => throw new CommandUnavailableException("Save failed.", cause)
				),
			])
		);

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest("file.save"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual("Save failed.", result.Message);
		Assert.AreSame(cause, result.Exception);
	}

	[TestMethod]
	public async Task Run_AnUnavailableHandlerWithNoCause_ReportsNoException()
	{
		var runner = new CommandRunner(
			new CommandCatalog([
				CommandDescriptor.Create<int>("file.save", CommandKind.Action, (_, _) => throw new CommandUnavailableException("Save failed.")),
			])
		);

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest("file.save"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.IsNull(result.Exception);
	}
}
