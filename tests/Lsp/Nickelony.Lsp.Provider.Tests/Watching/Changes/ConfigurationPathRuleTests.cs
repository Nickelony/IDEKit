namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ConfigurationPathRuleTests
{
	private static readonly string s_directory = Path.Combine(Path.GetTempPath(), "rule-workspace");

	[TestMethod]
	public void Create_WithNoNames_ReturnsTheHookItself()
	{
		Func<string, bool> hook = static _ => true;
		Assert.AreSame(hook, ConfigurationPathRule.Create([], hook, LocalPathComparisonPolicy.CaseSensitive));
	}

	[TestMethod]
	public void Create_AcceptsAFileWhoseNameEqualsAConfiguredName_InAnyDirectory()
	{
		Func<string, bool> rule = ConfigurationPathRule.Create([".rc", "settings.json"], static _ => false, LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(rule(Path.Combine(s_directory, ".rc")));
		Assert.IsTrue(rule(Path.Combine(s_directory, "nested", "settings.json")));
		Assert.IsFalse(rule(Path.Combine(s_directory, "settings.json.bak")));
		Assert.IsFalse(rule(Path.Combine(s_directory, "x.rc")));
	}

	[TestMethod]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public void Create_ComparesTheFileNameUnderTheGivenCaseRule(bool ignoreCase, bool accepted)
	{
		Func<string, bool> rule = ConfigurationPathRule.Create([".rc"], static _ => false, new LocalPathComparisonPolicy(ignoreCase));
		Assert.AreEqual(accepted, rule(Path.Combine(s_directory, ".RC")));
	}

	[TestMethod]
	public void Create_AsksTheHookOnlyForAPathNoNameAccepts()
	{
		var asked = new List<string>();

		Func<string, bool> rule = ConfigurationPathRule.Create(
			[".rc"],

			path =>
			{
				asked.Add(Path.GetFileName(path));
				return Path.GetFileName(path) == "custom.cfg";
			},

			LocalPathComparisonPolicy.CaseSensitive
		);

		Assert.IsTrue(rule(Path.Combine(s_directory, ".rc")));
		Assert.IsTrue(rule(Path.Combine(s_directory, "custom.cfg")));
		Assert.IsFalse(rule(Path.Combine(s_directory, "other.txt")));
		Assert.AreSequenceEqual(["custom.cfg", "other.txt"], asked);
	}
}
