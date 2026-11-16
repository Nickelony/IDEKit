namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Verifies how a result sets the variables of a login shell in the environment of the process.</summary>
[TestClass]
public sealed class LoginShellEnvironmentResultTests
{
	private static LoginShellEnvironmentResult Read(Dictionary<string, string> variables) => new(LoginShellEnvironmentOutcome.Read, variables);

	[TestMethod]
	public void ApplyToCurrentProcess_SetsTheVariablesAndNamesTheOnesThatChanged()
	{
		string added = "NICKELONY_TEST_" + Guid.NewGuid().ToString("N");
		string same = "NICKELONY_TEST_" + Guid.NewGuid().ToString("N");

		Environment.SetEnvironmentVariable(same, "kept");

		try
		{
			IReadOnlyList<string> changed = Read(new Dictionary<string, string> { [added] = "from the shell", [same] = "kept" })
				.ApplyToCurrentProcess();

			Assert.AreSequenceEqual([added], [.. changed]);

			Assert.AreEqual("from the shell", Environment.GetEnvironmentVariable(added));
			Assert.AreEqual("kept", Environment.GetEnvironmentVariable(same));
		}
		finally
		{
			Environment.SetEnvironmentVariable(added, null);
			Environment.SetEnvironmentVariable(same, null);
		}
	}

	[TestMethod]
	public void ApplyToCurrentProcess_OfAResultThatHoldsNoVariables_ChangesNothing()
	{
		string before = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

		IReadOnlyList<string> changed = new LoginShellEnvironmentResult(
			LoginShellEnvironmentOutcome.NotNeeded,
			new Dictionary<string, string>()
		).ApplyToCurrentProcess();

		Assert.IsEmpty(changed);
		Assert.AreEqual(before, Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
	}
}
