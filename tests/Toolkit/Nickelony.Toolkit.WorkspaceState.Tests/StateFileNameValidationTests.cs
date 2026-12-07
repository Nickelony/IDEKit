using Nickelony.Toolkit.ArchiveExtraction;
using Nickelony.Toolkit.FileOperations;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers the device-name rule of the state file names. The rule is the one of FileNamePolicy and of ConfinedPathResolver, which this package
/// does not reference, so the test of the rule is the one place that sees all three and pins them to the same answers.
/// </summary>
[TestClass]
public sealed class StateFileNameValidationTests
{
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("CON")]
	[DataRow("con")]
	[DataRow("PRN")]
	[DataRow("prn.tar.gz")]
	[DataRow("AUX")]
	[DataRow("Aux.txt")]
	[DataRow("NUL")]
	[DataRow("COM0")]
	[DataRow("COM1")]
	[DataRow("COM9.log")]
	[DataRow("LPT0")]
	[DataRow("LPT9")]
	[DataRow("lpt1.tar.gz")]
	[DataRow("COM\u00B9")]
	[DataRow("LPT\u00B2.x")]
	[DataRow("COM\u00B3")]
	[DataRow("NUL .txt")]
	[DataRow("CONIN$")]
	[DataRow("CONOUT$.x")]
	[DataRow("COM10")]
	[DataRow("CONSOLE.txt")]
	[DataRow("lpt.txt")]
	[DataRow("nul_x")]
	[DataRow("a.CON")]
	public void TheThreeDeviceNameRules_AgreeOnTheSameNames(string name)
	{
		using var temp = new TemporaryFolder();

		bool policyRefuses = FileNamePolicy.Windows.Validate(name) is { Severity: FileOperationSeverity.Error };
		bool resolverRefuses = Throws<InvalidDataException>(() => ConfinedPathResolver.Resolve(temp.Path, name));
		bool stateRefuses = Throws<ArgumentException>(() => StateFileNameValidation.Validate(name, nameof(name)));

		Assert.AreEqual(policyRefuses, resolverRefuses, $"FileNamePolicy and ConfinedPathResolver disagree about '{name}'.");
		Assert.AreEqual(policyRefuses, stateRefuses, $"FileNamePolicy and StateFileNameValidation disagree about '{name}'.");
	}

	private static bool Throws<TException>(Action action)
		where TException : Exception
	{
		try
		{
			action();
			return false;
		}
		catch (TException)
		{
			return true;
		}
	}
}
