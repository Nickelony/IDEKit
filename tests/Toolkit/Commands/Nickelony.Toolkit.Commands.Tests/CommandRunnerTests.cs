namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// Pins the contract of the runner: what each outcome means and what every run guarantees, one aspect per partial.
/// </summary>
[TestClass]
public sealed partial class CommandRunnerTests
{
	private static readonly IReadOnlyList<int> s_noSelection = [];

	private static CommandRunner CreateRunner(CommandRunnerOptions? options, params CommandDescriptor[] descriptors) =>
		new(new CommandCatalog(descriptors), options);

	[TestMethod]
	public void Constructor_NullCatalog_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new CommandRunner(null!));

	[TestMethod]
	public void Start_NullRequest_Throws()
	{
		CommandRunner runner = CreateRunner(options: null);
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.Start(null!));
	}

	[TestMethod]
	public void RunAsync_NullRequest_ThrowsAtTheCallAndDoesNotFaultATask()
	{
		CommandRunner runner = CreateRunner(options: null);
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.RunAsync(null!));
	}
}
