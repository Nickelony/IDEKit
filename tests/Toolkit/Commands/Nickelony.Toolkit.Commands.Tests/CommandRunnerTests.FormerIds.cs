namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_AFormerId_RunsTheCommandAndCommandRunCompletedReportsTheRequestAsSent()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => null).WithFormerIds("view.padding"));
		var log = new RecordingCommandRunCompletedLog(runner);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.padding"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("5", result.Value?.GetRawText());
		Assert.AreEqual("view.padding", log.Entries.Single().Request.CommandId);
	}

	[TestMethod]
	public void CanRun_AFormerId_IsTheAnswerForTheCommand()
	{
		string? reason = "Open a document first.";
		CommandRunner runner = CreateRunner(null, Margin(() => reason).WithFormerIds("view.padding"));

		Assert.IsFalse(runner.CanRun("view.padding"));
		Assert.AreEqual("Open a document first.", runner.GetUnavailableReason("view.padding"));

		reason = null;

		Assert.IsTrue(runner.CanRun("view.padding"));
	}
}
