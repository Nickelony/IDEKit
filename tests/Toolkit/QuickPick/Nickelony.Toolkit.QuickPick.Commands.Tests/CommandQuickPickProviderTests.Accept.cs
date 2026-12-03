using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.QuickPick.Commands.Tests;

public sealed partial class CommandQuickPickProviderTests
{
	private static QuickPickAcceptRequest Accepting(string id) => new(new QuickPickItem(id, id), string.Empty);

	[TestMethod]
	public async Task AcceptAsync_RunsTheCommandOfTheItemThroughTheRunner()
	{
		List<string> ran = [];

		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save", ran: ran), TestCommands.Simple("file.open", "Open", ran: ran)]);
		var runner = new CommandRunner(catalog);

		List<CommandRunCompletedEventArgs> reported = [];

		runner.CommandRunCompleted += (_, e) => reported.Add(e);

		await new CommandQuickPickProvider(runner).AcceptAsync(Accepting("file.open"));

		Assert.AreSequenceEqual(["file.open"], [.. ran]);
		Assert.AreSequenceEqual(["file.open"], [.. reported.Select(e => e.Request.ToString())]);
		Assert.AreSequenceEqual([CommandRunOutcome.Completed], [.. reported.Select(e => e.Result.Outcome)]);
	}

	[TestMethod]
	public async Task AcceptAsync_ACommandThatFails_CompletesTheTaskAndReportsThroughCommandRunCompleted()
	{
		var catalog = new CommandCatalog([TestCommands.WithHandler("file.save", (_, _) => throw new InvalidOperationException("The disk is full."))]);
		var runner = new CommandRunner(catalog);

		List<CommandRunCompletedEventArgs> reported = [];

		runner.CommandRunCompleted += (_, e) => reported.Add(e);

		Task accept = new CommandQuickPickProvider(runner).AcceptAsync(Accepting("file.save"));

		await accept;

		Assert.IsTrue(accept.IsCompletedSuccessfully);
		Assert.AreEqual(CommandRunOutcome.Failed, reported.Single().Result.Outcome);
		Assert.AreEqual("The disk is full.", reported.Single().Result.Message);
	}

	[TestMethod]
	public async Task AcceptAsync_ACommandThatIsUnavailable_ReportsItsReasonThroughCommandRunCompleted()
	{
		var catalog = new CommandCatalog([
			TestCommands.WithHandler("edit.format", (_, _) => throw new CommandUnavailableException("No document is open.")),
		]);

		var runner = new CommandRunner(catalog);

		List<CommandRunCompletedEventArgs> reported = [];

		runner.CommandRunCompleted += (_, e) => reported.Add(e);

		await new CommandQuickPickProvider(runner).AcceptAsync(Accepting("edit.format"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, reported.Single().Result.Outcome);
		Assert.AreEqual("No document is open.", reported.Single().Result.Message);
	}

	[TestMethod]
	public async Task AcceptAsync_AnItemWhoseCommandLeftTheCatalogSinceTheListing_IsReportedAsNotFound()
	{
		var runner = new CommandRunner(new CommandCatalog([]));
		List<CommandRunCompletedEventArgs> reported = [];

		runner.CommandRunCompleted += (_, e) => reported.Add(e);

		await new CommandQuickPickProvider(runner).AcceptAsync(Accepting("file.save"));

		Assert.AreEqual(CommandRunOutcome.NotFound, reported.Single().Result.Outcome);
	}

	[TestMethod]
	public async Task AcceptAsync_ACommandThatWaitsForAPerson_DoesNotHoldTheTask()
	{
		var release = new TaskCompletionSource();
		var finished = new TaskCompletionSource<CommandRunOutcome>();

		var catalog = new CommandCatalog([TestCommands.WithHandler("window.settings", (_, _) => release.Task, CommandKind.Interactive)]);
		var runner = new CommandRunner(catalog);

		runner.CommandRunCompleted += (_, e) => finished.TrySetResult(e.Result.Outcome);

		Task accept = new CommandQuickPickProvider(runner).AcceptAsync(Accepting("window.settings"));

		// The controller accepts nothing until this task completes, and a dialog that stays open must not block the next accept.
		Assert.IsTrue(accept.IsCompletedSuccessfully);
		Assert.IsFalse(finished.Task.IsCompleted);

		release.SetResult();

		Assert.AreEqual(CommandRunOutcome.Completed, await finished.Task.WaitAsync(TimeSpan.FromSeconds(10)));
		await accept;
	}

	[TestMethod]
	public void Accept_ThroughTheController_ClosesThePaletteAndRunsTheCommand()
	{
		List<string> ran = [];

		var catalog = new CommandCatalog([TestCommands.Simple("file.save", "Save", ran: ran), TestCommands.Simple("file.open", "Open", ran: ran)]);
		var provider = new CommandQuickPickProvider(new CommandRunner(catalog));

		using var host = new QuickPickTestHost(provider);

		host.Open(">");
		host.Type(">sav");

		Assert.AreSequenceEqual(["Save"], [.. host.Labels]);
		Assert.IsTrue(host.Accept());
		Assert.AreSequenceEqual(["file.save"], [.. ran]);
		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public void Accept_AFailingCommandThroughTheController_LeavesNoFaultOfThePalette()
	{
		var catalog = new CommandCatalog([TestCommands.WithHandler("file.save", (_, _) => throw new InvalidOperationException("The disk is full."))]);
		var runner = new CommandRunner(catalog);

		List<CommandRunCompletedEventArgs> reported = [];

		runner.CommandRunCompleted += (_, e) => reported.Add(e);

		using var host = new QuickPickTestHost(new CommandQuickPickProvider(runner));

		host.Open(">");

		Assert.IsTrue(host.Accept());
		Assert.IsFalse(host.Controller.State.IsOpen);
		Assert.IsEmpty(host.Faults);
		Assert.AreEqual(CommandRunOutcome.Failed, reported.Single().Result.Outcome);
	}

	[TestMethod]
	public void Accept_ADimmedCommandThroughTheController_RunsNothing()
	{
		List<string> ran = [];

		var catalog = new CommandCatalog([
			TestCommands.Simple(id: "file.save", title: "Save", ran: ran, availability: () => "Open a document first."),
		]);

		var provider = new CommandQuickPickProvider(new CommandRunner(catalog));

		using var host = new QuickPickTestHost(provider);

		host.Open(">");

		Assert.IsFalse(host.Accept());
		Assert.IsEmpty(ran);
		Assert.IsTrue(host.Controller.State.IsOpen);
	}

	[TestMethod]
	public async Task AcceptAsync_AnUnavailableCommandThatIsAcceptedAnyway_EndsAsUnavailableWithTheReasonAndRunsNoHandler()
	{
		List<string> ran = [];

		var catalog = new CommandCatalog([
			TestCommands.Simple(id: "file.save", title: "Save", ran: ran, availability: () => "Open a document first."),
		]);

		var runner = new CommandRunner(catalog);

		List<CommandRunCompletedEventArgs> reported = [];

		runner.CommandRunCompleted += (_, e) => reported.Add(e);

		await new CommandQuickPickProvider(runner).AcceptAsync(Accepting("file.save"));

		Assert.IsEmpty(ran);
		Assert.AreEqual(CommandRunOutcome.Unavailable, reported.Single().Result.Outcome);
		Assert.AreEqual("Open a document first.", reported.Single().Result.Message);
	}

	[TestMethod]
	public void Open_TheCommandRunLastComesFirstTheNextTime()
	{
		List<string> ran = [];
		var catalog = new CommandCatalog([TestCommands.Simple("a.first", "Alpha", ran: ran), TestCommands.Simple("b.second", "Beta", ran: ran)]);

		using var host = new QuickPickTestHost(new CommandQuickPickProvider(new CommandRunner(catalog)));

		host.Open(">");
		host.Type(">beta");
		Assert.IsTrue(host.Accept());

		host.Open(">");

		Assert.AreSequenceEqual(["--recently used--", "Beta", "--other commands--", "Alpha"], [.. host.RowTexts]);
	}

	[TestMethod]
	public void TheMembers_ANullRequestThrows()
	{
		var catalog = new CommandCatalog([]);
		var provider = new CommandQuickPickProvider(new CommandRunner(catalog));

		Assert.ThrowsExactly<ArgumentNullException>(() => provider.AcceptAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => provider.GetItemsAsync(null!));
	}
}
